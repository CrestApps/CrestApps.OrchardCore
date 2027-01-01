using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Payroll.Core;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.TaxBandits.Models;
using CrestApps.OrchardCore.Taxation.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// Writes the returns of the states that list each employee too. Every shape is one the sandbox of TaxBandits took.
/// </summary>
internal sealed class TaxBanditsStatePeopleWriter : TaxBanditsStateFormWriter
{
    private const int NameLength = 20;

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxBanditsStatePeopleWriter"/> class.
    /// </summary>
    /// <param name="filing">The filing.</param>
    /// <param name="employer">The employer.</param>
    /// <param name="detail">The pay runs behind the filing.</param>
    /// <param name="options">The choices made for the submission.</param>
    /// <param name="problems">Where to add what is missing or can't be sent.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TaxBanditsStatePeopleWriter(PayrollFiling filing, Employer employer, TaxBanditsStateDetail detail, IReadOnlyDictionary<string, string> options, IList<string> problems, IStringLocalizer stringLocalizer)
        : base(filing, employer, detail, options, problems, stringLocalizer)
    {
    }

    /// <inheritdoc/>
    protected override (string Name, JsonObject Form) WriteForm()
        => Filing.Form.ToUpperInvariant() switch
        {
            "US-ME-941ME" => ("Form941ME", Maine()),
            "US-NY-NYS45" => ("FormNYS45", NewYork()),
            _ => throw new InvalidOperationException($"'{Filing.Form}' doesn't list people."),
        };

    private JsonObject Maine()
    {
        Refuse("2b", S["Line 2b is for an amended return, which TaxBandits doesn't take from here: file it on the state's own site."]);

        // The state lists whom it withheld from: TaxBandits refuses anyone without tax.
        var people = Detail.People.Where(person => person.Tax != 0).ToList();

        RequirePeople(people.Sum(person => person.Tax), "1");

        var form = new JsonObject
        {
            ["WHIdNum"] = Account(),
            ["IsSch2Wavier"] = people.Count == 0,
            ["IsFinalReturn"] = false,
            ["IsNoWageReported"] = Detail.People.Count == 0,
            ["DepositSchTyp"] = IsSemiWeekly ? "SEMIWEEKLY" : "QUARTERLY",
            ["TotTaxWH"] = Line("1"),
            ["TotTaxPaid"] = Line("2c"),
            ["TotWHDue"] = Line("3a"),
            ["Overpayment"] = Line("3b"),
            ["TotTaxLiab"] = Line("5"),
            ["TotWHAmt"] = Line("6"),
        };

        if (people.Count > 0)
        {
            form["EmpDetails"] = new JsonArray([.. people.Select(person =>
            {
                var entry = Person(person, "EmployeeSequenceId");

                entry["Address"] = TaxBanditsBusinessWriter.StateAddress(person.Profile?.HomeAddress);
                entry["TaxWH"] = Round(person.Tax);

                return (JsonNode)entry;
            })]);
        }

        if (!IsSemiWeekly)
        {
            if (!IsQuarterly)
            {
                RefuseSchedule();
            }

            Refuse("2a", S["Line 2a has deposits, which TaxBandits takes only from an employer that deposits twice a week. Choose 'Semiweekly' on the employer's tax registration with the state if that is its schedule, or file it on the state's own site."]);

            return form;
        }

        if (Detail.Deposits.Sum(deposit => deposit.Amount) != Line("5"))
        {
            Problems.Add(S["Line 5 says {0} was paid, and the deposits recorded for the quarter add up to {1}. The form asks for each payment: record the missing deposits and prepare the form again.", Line("5"), Detail.Deposits.Sum(deposit => deposit.Amount)]);
        }

        // Each payment stands on the day the wages it is for were paid.
        var payments = Detail.Deposits
            .Select(deposit => (Day: Detail.Days.Select(day => day.Day).LastOrDefault(day => day >= deposit.PeriodStart && day <= deposit.PeriodEnd) is var day && day != default ? day : deposit.PeriodEnd, deposit.Amount))
            .GroupBy(payment => payment.Day)
            .OrderBy(day => day.Key)
            .Select(day => (Day: day.Key, Amount: day.Sum(payment => payment.Amount)))
            .ToList();
        var depositor = new JsonObject();

        for (var month = 1; month <= 3; month++)
        {
            var ofMonth = payments.Where(payment => MonthOf(payment.Day) == month).ToList();

            if (ofMonth.Count > 0)
            {
                depositor[string.Create(CultureInfo.InvariantCulture, $"Month{month}PaymentDetails")] = new JsonArray([.. ofMonth.Select(payment => (JsonNode)new JsonObject { ["PaymentDt"] = Date(payment.Day), ["PaymentAmt"] = Round(payment.Amount) })]);
            }

            depositor[string.Create(CultureInfo.InvariantCulture, $"TotMonth{month}TaxLiab")] = Round(ofMonth.Sum(payment => payment.Amount));
        }

        form["SemiWeeklyDepositor"] = depositor;

        return form;
    }

    private JsonObject NewYork()
    {
        // Who has neither wages nor tax in the state isn't on it.
        var people = Detail.People.Where(person => person.InsuredWages != 0 || person.Tax != 0 || person.CityTax != 0 || person.YonkersTax != 0).ToList();

        RequirePeople(people.Sum(person => person.Tax + person.CityTax + person.YonkersTax), "24");
        RequirePeople(people.Sum(person => person.InsuredWages), "1");

        if (Detail.UnemploymentRate is null && Line("3") != 0)
        {
            Problems.Add(S["Enter the unemployment insurance rate New York gave the employer, tax code {0}, on the employer.", "US-NY-SUI"]);
        }

        var owed = Line("8") - Line("9");
        var withholding = Line("20") - Line("21");
        var tax = new JsonObject
        {
            ["WHIdNum"] = Account(),
            ["TotTaxWH"] = Line("13"),
            ["Overpayment"] = Line("14"),
            ["TaxPaid"] = Line("15"),
            ["TotPayment"] = Line("17"),
            ["BalanceDue"] = withholding,
        };

        if (withholding < 0)
        {
            tax["OverPaymentRecoveryType"] = Overpayment(TaxBanditsChoices.ApplyToNextReturn);

            // Its documentation allows a credit, and its sandbox fails on one.
            if ((string)tax["OverPaymentRecoveryType"] != TaxBanditsChoices.Refund)
            {
                Problems.Add(S["TaxBandits doesn't take New York's overpayment as a credit on the next return: choose a refund, or file the form on the state's own site."]);
            }
        }

        return new JsonObject
        {
            ["IsBusinessTransferred"] = false,
            ["IsDepHealthInsurance"] = false,
            ["IsCloseWHAcc"] = false,
            ["IsSeasonal"] = false,
            ["UIDetails"] = new JsonObject
            {
                ["UIIdNum"] = Account(IncomeTaxCategories.Unemployment),
                ["NumOfEmp"] = new JsonObject { ["Month1Emp"] = Count("a"), ["Month2Emp"] = Count("b"), ["Month3Emp"] = Count("c") },
                ["TotWages"] = Line("1"),
                ["TotExcessWages"] = Line("2"),
                ["TotTaxableWages"] = Line("3"),
                ["UITaxRate"] = (Detail.UnemploymentRate ?? 0).ToString("0.###", CultureInfo.InvariantCulture),
                ["UITaxDue"] = Line("4"),
                ["TotReEmpContrib"] = Line("5"),
                ["UISubTotal"] = Line("6"),
                ["Underpayment"] = Line("7"),
                ["BalanceDue"] = Line("8"),
                ["Overpayment"] = Line("9"),
                ["UITotDue"] = owed,
                // TaxBandits takes an overpayment only as one to refund.
                ["IsLiabRefund"] = owed < 0,
            },
            ["WHDetails"] = tax,
            ["TotTaxDue"] = Line("22"),
            ["EmployeeDetails"] = new JsonArray([.. people.Select(person =>
            {
                var entry = Person(person, "EmpSequenceId");

                entry["USAddress"] = TaxBanditsText.Address(person.Profile?.HomeAddress);
                entry["WageType"] = "REGULAR";
                entry["UIGrossWages"] = Round(person.InsuredWages);
                entry["UIExcessWages"] = Round(person.InsuredWages - person.TaxableWages);
                entry["UITaxableWages"] = Round(person.TaxableWages);
                entry["FedGrossWages"] = Round(person.FederalWages);
                entry["NYSWH"] = Round(person.Tax);
                entry["NYCWH"] = Round(person.CityTax);
                entry["YonkersWH"] = Round(person.YonkersTax);

                return (JsonNode)entry;
            })]),
            ["TotUIGrossWages"] = Line("1"),
            ["TotUIExcessWages"] = Line("2"),
            ["TotUITaxableWages"] = Line("3"),
            ["TotFedGrossWages"] = Round(people.Sum(person => person.FederalWages)),
            ["TotNYSTaxWH"] = Line("23h"),
            ["TotNYCTaxWH"] = Line("23i"),
            ["TotYonkersWH"] = Line("23j"),
            ["TotTaxWH"] = Line("24"),
        };
    }

    private JsonObject Person(TaxBanditsStatePerson person, string sequence)
    {
        var (first, middle, last, suffix) = PersonNames.Split(person.Name);

        if (person.Profile is null)
        {
            Problems.Add(S["{0} no longer has a pay profile, which has the address and the tax id of the form.", person.Name]);
        }
        else if (!TaxBanditsText.IsComplete(person.Profile.HomeAddress))
        {
            Problems.Add(S["{0} needs a complete address in the United States on the pay profile, with a two-letter state and a ZIP code.", person.Name]);
        }

        if (string.IsNullOrEmpty(first) || string.IsNullOrEmpty(last) || first.Length > NameLength || last.Length > NameLength)
        {
            Problems.Add(S["{0} needs a first and a last name of at most {1} characters each.", person.Name, NameLength]);
        }

        return new JsonObject
        {
            // The tax id is added as it is sent, by the profile's id.
            [sequence] = person.Profile?.ItemId,
            ["SSN"] = null,
            ["FirstNm"] = first,
            ["MiddleNm"] = TaxBanditsText.Fit(middle, NameLength),
            ["LastNm"] = last,
            ["Suffix"] = suffix,
        };
    }

    private void RequirePeople(decimal total, string line)
    {
        if (Round(total) != Line(line))
        {
            Problems.Add(S["Line {0} says {1}, and the amounts of each employee add up to {2}. Prepare the form again.", line, Line(line), total]);
        }
    }
}
