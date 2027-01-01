using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.TaxBandits.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// Writes a state's yearly reconciliation from the lines of its filing, as the TaxBandits API 1.7.3 takes it.
/// </summary>
internal sealed class TaxBanditsReconciliationWriter
{
    private static readonly string[] _months = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];

    private readonly PayrollFiling _filing;
    private readonly Employer _employer;
    private readonly IList<string> _problems;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxBanditsReconciliationWriter"/> class.
    /// </summary>
    /// <param name="filing">The reconciliation's filing.</param>
    /// <param name="employer">The employer.</param>
    /// <param name="problems">Gets what is missing.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TaxBanditsReconciliationWriter(PayrollFiling filing, Employer employer, IList<string> problems, IStringLocalizer stringLocalizer)
    {
        _filing = filing;
        _employer = employer;
        _problems = problems;
        S = stringLocalizer;
    }

    /// <summary>
    /// Writes it.
    /// </summary>
    /// <param name="deposits">The withholding the employer deposited with the state for the year.</param>
    /// <param name="overpayment">What becomes of an overpayment, one of <see cref="TaxBanditsChoices"/>.</param>
    /// <returns>The reconciliation.</returns>
    public JsonObject Write(IReadOnlyCollection<TaxDeposit> deposits, string overpayment)
        => TaxBanditsForms.StateOf(_filing.Form) switch
        {
            "AL" => new JsonObject { ["FormA3"] = Alabama(deposits, overpayment) },
            "CT" => new JsonObject { ["FormCTW3"] = Connecticut() },
            "ID" => new JsonObject { ["Form967"] = Idaho() },
            "MD" => new JsonObject { ["FormMW508"] = Maryland() },
            "WV" => new JsonObject { ["FormIT103"] = WestVirginia() },
            _ => null,
        };

    private JsonObject Alabama(IReadOnlyCollection<TaxDeposit> deposits, string overpayment)
    {
        var paid = Enumerable.Range(1, 12).Select(month => deposits.Where(deposit => deposit.PeriodEnd.Month == month).Sum(deposit => deposit.Amount)).ToArray();
        var balance = Line("3");

        if (paid.Sum() != Line("1"))
        {
            _problems.Add(S["Line 1 says {0} was paid, and the deposits recorded for the year add up to {1}. The form asks for each month's payment: record the missing deposits and prepare the form again.", Line("1"), paid.Sum()]);
        }

        var payment = new JsonObject
        {
            ["TotTaxRemitt"] = Line("1"),
            ["TotTaxWH1099W2"] = Line("2"),
            ["TotTaxDue"] = Math.Max(0, balance),
            ["TotOverpayment"] = Math.Max(0, -balance),
            ["IsInternationalACHTxn"] = false,
        };

        if (balance > 0)
        {
            // The employer pays it: nothing is taken from a bank account.
            payment["PaymentMethod"] = "EFT Credit";
        }
        else if (balance < 0)
        {
            payment["OverpaymentType"] = balance <= -100 && overpayment == TaxBanditsChoices.Refund ? "Refund" : "Credit";
        }

        return new JsonObject
        {
            ["ALWithHoldingID"] = Account(),
            ["NumOf1099W2"] = Count("Statements"),
            ["IncomeTaxWHAndRemitt"] = new JsonArray([.. _months.Select((name, index) => (JsonNode)new JsonObject
            {
                ["Month"] = name,
                ["TaxWH"] = Line($"M{(index + 1).ToString(CultureInfo.InvariantCulture)}"),
                ["TaxRemitt"] = paid[index],
            })]),
            ["PaymentDetails"] = payment,
        };
    }

    private JsonObject Connecticut()
        => new()
        {
            ["CTWithHoldingID"] = Account(),
            ["IsHouseHoldEr"] = _employer.GetTaxBanditsSettings().KindOfPayer == "HOUSEHOLD",
            ["TotTaxWH"] = Line("1"),
            ["TotWages"] = Line("2"),
            ["TotNumOfW2Forms"] = Count("3"),
            ["CTTaxWH"] = new JsonObject
            {
                ["Qtr1"] = Line("Q1"),
                ["Qtr2"] = Line("Q2"),
                ["Qtr3"] = Line("Q3"),
                ["Qtr4"] = Line("Q4"),
                ["TotTaxWH"] = Line("Q1") + Line("Q2") + Line("Q3") + Line("Q4"),
            },
        };

    private JsonObject Idaho()
    {
        var cycle = Registration()?.DepositFrequency switch
        {
            DepositSchedules.Annual => "Annual",
            DepositSchedules.Quarterly => "Quarterly",
            DepositSchedules.Monthly => "Monthly",
            DepositSchedules.TwiceMonthly => "SemiMonthly",
            _ => null,
        };

        if (cycle is null)
        {
            _problems.Add(S["Choose how often the employer deposits with Idaho on its tax registration: twice a month, every month, every quarter or every year."]);
        }

        NoContractors("9");

        return new JsonObject
        {
            ["IDWithholdingID"] = Account(),
            ["TotWagesW2"] = Line("1"),
            ["TotTaxWHW2"] = Line("2"),
            ["NumOfW2Forms"] = Count("8"),
            ["TotTaxWH1099"] = 0,
            ["NumOf1099Forms"] = 0,
            ["TotNumOf1099W2"] = Count("10"),
            ["TotTaxWH"] = Line("2"),
            ["WHTaxPaid"] = Line("3"),
            ["BalanceDue"] = Math.Max(0, Line("4")),
            ["Overpayment"] = Math.Max(0, -Line("4")),
            ["PenaltyOnBalanceDue"] = Line("5"),
            ["InterestOnBalanceDue"] = Line("6"),
            ["BalanceDuePenaltyInt"] = Math.Max(0, Line("7")),
            ["LateFilingPenalty"] = Line("11"),
            ["TotBalanceDue"] = Line("12a"),
            ["TotOverPayment"] = Line("12b"),
            ["Is1099CFSF"] = false,
            ["FilingCycle"] = cycle,
        };
    }

    private JsonObject Maryland()
    {
        var industry = TaxBanditsText.Digits(_employer.GetUnitedStatesSettings().IndustryCode);

        if (industry.Length != 6)
        {
            _problems.Add(S["The employer needs its industry code (NAICS), six digits, on its 'United States' card."]);
        }

        if (string.IsNullOrWhiteSpace(_employer.SignatoryName) || string.IsNullOrWhiteSpace(_employer.SignatoryTitle))
        {
            _problems.Add(S["The employer needs the name and the title of the person who signs."]);
        }

        // TaxBandits refuses a right balance due or overpayment of this form, and takes only a wrong one.
        if (Line("4") != 0 || Line("5") != 0)
        {
            _problems.Add(S["TaxBandits can't take this form with tax due or an overpayment. Record the payment that settles it and prepare the form again, or file it on the state's own site."]);
        }

        return new JsonObject
        {
            ["MDWithHoldingID"] = Account(),
            ["NAICSCd"] = industry,
            ["NumOfW2Forms"] = Count("1a"),
            ["NumOf1099Forms"] = 0,
            ["NumOfW21099Forms"] = Count("1a"),
            ["TotWagesW2"] = Line("Payroll"),
            ["TotTaxWHW2"] = Line("3a"),
            ["TotTaxWH1099"] = 0,
            ["TotTaxWH1099W2"] = Line("3a"),
            ["TotTaxWH"] = Line("3a"),
            ["TaxReportedMW506"] = Line("2"),
            ["TaxExemptCreditMW508CR"] = Line("3d"),
            ["TotWHTaxPaid"] = Line("3c"),
            ["TotStatePickUpAmount"] = Line("Pickup"),
            ["IsCompleteFiling"] = true,
            ["IsAdditional1099"] = false,
            ["IsAdditionalW2"] = false,
            ["EmployerRep"] = new JsonObject
            {
                ["Name"] = TaxBanditsText.Fit(_employer.SignatoryName, 35),
                ["Title"] = TaxBanditsText.Fit(_employer.SignatoryTitle, 35),
                ["PhNo"] = TaxBanditsText.Digits(_employer.ContactPhone) is { Length: 11 } phone ? phone[1..] : TaxBanditsText.Digits(_employer.ContactPhone),
            },
        };
    }

    private JsonObject WestVirginia()
    {
        NoContractors("Contractors");

        return new JsonObject
        {
            ["WVWithHoldingID"] = Account(),
            ["NumOf1099W2"] = Count("Statements"),
            ["TotalTaxWH1099W2"] = Line("B"),
            ["WHTaxDue"] = new JsonObject
            {
                ["WVTaxQ1"] = Line("Q1"),
                ["WVTaxQ2"] = Line("Q2"),
                ["WVTaxQ3"] = Line("Q3"),
                ["WVTaxQ4"] = Line("Q4"),
                ["TotalForYear"] = Line("A"),
            },
        };
    }

    // The state gets one reconciliation for both, and Payroll doesn't send it the Forms 1099.
    private void NoContractors(string number)
    {
        if (Line(number) != 0)
        {
            _problems.Add(S["The form counts Forms 1099 on line {0}, and the state's copies of those aren't sent from here: file it on the state's own site.", number]);
        }
    }

    // The account of the income tax, before one that names no taxes.
    private string Account()
        => Registration()?.AccountId.Trim();

    private EmployerTaxRegistration Registration()
        => _employer.Registrations
            .Where(registration => string.Equals(registration.Jurisdiction, _filing.Form[..5], StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(registration.AccountId))
            .Where(registration => registration.Categories is not { Count: > 0 } categories || categories.Contains(Taxation.Models.IncomeTaxCategories.IncomeTax, StringComparer.OrdinalIgnoreCase))
            .OrderBy(registration => registration.Categories is { Count: > 0 } ? 0 : 1)
            .FirstOrDefault();

    private decimal Line(string number)
        => Math.Round(_filing.Boxes.GetValueOrDefault(number), 2, MidpointRounding.AwayFromZero);

    private int Count(string number)
        => (int)_filing.Boxes.GetValueOrDefault(number);
}
