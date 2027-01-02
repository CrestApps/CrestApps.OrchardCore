using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.TaxBandits.Models;
using CrestApps.OrchardCore.Taxation.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// Writes the unemployment returns of the states, which list the wages of each employee. Every shape is one the sandbox of
/// TaxBandits took and gave back whole.
/// </summary>
internal sealed class TaxBanditsStateWageWriter : TaxBanditsStateFormWriter
{
    private const string Sequence = "EmployeeSequenceId";
    private const int MaineLicenseLength = 7;

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxBanditsStateWageWriter"/> class.
    /// </summary>
    /// <param name="filing">The filing.</param>
    /// <param name="employer">The employer.</param>
    /// <param name="detail">The pay runs behind the filing.</param>
    /// <param name="options">The choices made for the submission.</param>
    /// <param name="problems">Where to add what is missing or can't be sent.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TaxBanditsStateWageWriter(PayrollFiling filing, Employer employer, TaxBanditsStateDetail detail, IReadOnlyDictionary<string, string> options, IList<string> problems, IStringLocalizer stringLocalizer)
        : base(filing, employer, detail, options, problems, stringLocalizer)
    {
    }

    /// <inheritdoc/>
    protected override (string Name, JsonObject Form) WriteForm()
        => Filing.Form.ToUpperInvariant() switch
        {
            "US-AK-TQ01C" => ("FormTQ01C", Alaska()),
            "US-CA-DE9" => ("FormDE9", California()),
            "US-FL-RT6" => ("FormRT6", Florida()),
            "US-IL-UI340" => ("FormIL340", Illinois()),
            "US-ME-UC1" => ("FormMEUC1", Maine()),
            "US-PA-UC2" => ("FormUC2", Pennsylvania()),
            "US-VT-C101" => ("FormC101", Vermont()),
            _ => throw new InvalidOperationException($"'{Filing.Form}' is not a state's unemployment return."),
        };

    private JsonObject Alaska()
    {
        var people = Insured("2", "4");

        foreach (var person in people.Where(person => person.Profile is { } profile && (string.IsNullOrEmpty(profile.OccupationCode) || string.IsNullOrEmpty(profile.WorkAreaCode))))
        {
            Problems.Add(S["{0} needs an occupation code and a work area code on the pay profile: Alaska asks for both.", person.Name]);
        }

        return new JsonObject
        {
            ["UIIdNum"] = Account(IncomeTaxCategories.Unemployment),
            ["IsNoWageRptd"] = people.Count == 0,
            ["IsOutOfStateWages"] = people.Exists(person => person.Wage is { OtherTaxableWagesOfYear: not 0 }),
            ["TotGrossWages"] = Line("2"),
            ["TotTaxableWages"] = Line("4"),
            ["TotExcessWages"] = Line("3"),
            ["UITaxRate"] = UnemploymentRate(),
            ["UITaxDue"] = Line("5"),
            ["EmpUITaxDue"] = Line("6"),
            ["TotUITaxDue"] = Line("7"),
            ["TaxPaid"] = 0,
            ["NumOfEmp"] = Employees("TotMonth{0}Emp", "1"),
            ["EmpDetails"] = List(people, person =>
            {
                var entry = WithAddress(person);

                entry["GrossWages"] = Round(person.InsuredWages);
                entry["OccupationCd"] = person.Profile?.OccupationCode;
                entry["GeogrCd"] = person.Profile?.WorkAreaCode;

                return entry;
            }),
        };
    }

    private JsonObject California()
    {
        // The agency's own file reports whoever has pay under either insurance or tax withheld.
        var people = Detail.People.Where(person => person.Wage is { } wage && (wage.Wages != 0 || wage.IncomeTaxWages != 0 || wage.IncomeTaxWithheld != 0)).ToList();

        RequirePeople(people.Sum(person => person.Wage.Wages), "A");
        RequirePeople(people.Sum(person => person.Wage.IncomeTaxWithheld), "G");

        foreach (var person in people.Where(person => string.IsNullOrEmpty(person.Wage.WagePlanCode)))
        {
            Problems.Add(S["{0} has no wage plan code. Run the recipe 'United States payroll: the layouts of state wage files' when the site has none, and otherwise check why the person has unemployment insurance without disability insurance.", person.Name]);
        }

        return new JsonObject
        {
            ["AccNum"] = Account(IncomeTaxCategories.Unemployment),
            ["IsNoWageRptd"] = people.Count == 0,
            ["IsFinalReturn"] = false,
            ["TotGrossWages"] = Line("A"),
            ["UITaxRate"] = RateText(UnemploymentRate()),
            ["TotTaxableWages"] = Line("B"),
            ["UITaxDue"] = Line("D"),
            ["ETTTaxDue"] = Line("E"),
            ["SDITaxableWages"] = Line("C"),
            ["SDITaxDue"] = Line("F"),
            ["PITWH"] = Line("G"),
            ["TotTaxDue"] = Line("H"),
            ["TotTaxPaid"] = Line("I"),
            ["BalanceDue"] = Line("J"),
            // The form of the filing has no count: the agency takes it from the wages, as the months someone was paid for.
            ["NumOfEmp"] = new JsonObject
            {
                ["TotMonth1Emp"] = people.Count(person => person.Wage.Month1),
                ["TotMonth2Emp"] = people.Count(person => person.Wage.Month2),
                ["TotMonth3Emp"] = people.Count(person => person.Wage.Month3),
            },
            ["EmpDetails"] = List(people, person =>
            {
                var entry = Person(person, Sequence, needsAddress: false);

                entry["WageCode"] = person.Wage.WagePlanCode;
                entry["TotalWages"] = Round(person.Wage.Wages);
                entry["PITWages"] = Round(person.Wage.IncomeTaxWages);
                entry["PITTaxWH"] = Round(person.Wage.IncomeTaxWithheld);

                return entry;
            }),
        };
    }

    private JsonObject Florida()
    {
        var people = Insured("2", "4");

        if (people.Count == 0)
        {
            Problems.Add(S["TaxBandits doesn't take this form for a quarter without wages: file it on the state's own site."]);
        }

        // Someone whose wages in another state already count toward Florida's wage base is on a list of their own.
        var elsewhere = people.Where(IsElsewhere).ToList();
        var form = new JsonObject
        {
            ["IsDiffMailAddr"] = false,
            ["UIIdNum"] = Account(IncomeTaxCategories.Unemployment),
            ["IsFinalReturn"] = false,
            ["NumOfEmp"] = Employees("TotMonth{0}Emp", "1"),
            ["TotGrossWages"] = Line("2"),
            ["TotExcessWages"] = Line("3"),
            ["TotTaxableWages"] = Line("4"),
            ["UITaxRate"] = RateText(UnemploymentRate()),
            ["UITaxDue"] = Line("5"),
            ["Penalty"] = Line("6"),
            ["Interest"] = Line("7"),
            // Its sandbox refuses a fee of zero.
            ["InstFee"] = Line("8") == 0 ? null : Line("8"),
            ["TotUIDue"] = Line("9a"),
            ["IsSoleHHEmpOnly"] = false,
            ["IsOutOfStateWages"] = elsewhere.Count > 0,
            ["FLEmpDetails"] = new JsonArray([.. people.Where(person => !IsElsewhere(person)).Select(Here)]),
        };

        if (elsewhere.Count > 0)
        {
            form["OutOfStateEmpDetails"] = new JsonArray([.. elsewhere.Select(person =>
            {
                var entry = Here(person);

                entry["OutOfStateGrossWages"] = Round(person.Wage.OtherWagesOfYear);
                entry["OutOfStateTaxableWages"] = Round(person.Wage.OtherTaxableWagesOfYear);

                return (JsonNode)entry;
            })]);
            form["TotOutOfStateGrossWages"] = Round(elsewhere.Sum(person => person.Wage.OtherWagesOfYear));
            form["TotOutOfStateTaxableWages"] = Round(elsewhere.Sum(person => person.Wage.OtherTaxableWagesOfYear));
        }

        return form;

        static bool IsElsewhere(TaxBanditsStatePerson person)
            => person.Wage is { OtherTaxableWagesOfYear: > 0 };

        JsonObject Here(TaxBanditsStatePerson person)
        {
            var entry = WithAddress(person);

            // Its sandbox fails on a suffix that isn't there.
            entry["Suffix"] = (string)entry["Suffix"] ?? string.Empty;
            entry["FLGrossWages"] = Round(person.InsuredWages);
            entry["FLTaxableWages"] = Round(person.TaxableWages);
            entry["EduEmpWages"] = 0;

            return entry;
        }
    }

    private JsonObject Illinois()
    {
        var people = Insured("2", "4");
        var rate = UnemploymentRate();

        if (Line("5A") != 0 && Line("5A") != Round(Line("4") * rate / 100))
        {
            Problems.Add(S["Line 5A has the lower contribution of an employer with small wages, and TaxBandits takes only the employer's full rate: file the form on the state's own site."]);
        }

        return new JsonObject
        {
            ["IsFinalReturn"] = false,
            ["IsNoWageRptd"] = people.Count == 0,
            ["UIIdNum"] = Account(IncomeTaxCategories.Unemployment),
            ["EmployerTaxType"] = "TAXABLE_EMPLOYER",
            ["TotGrossWages"] = Line("2"),
            ["TotExcessWages"] = Line("3"),
            ["TotTaxableWages"] = Line("4"),
            ["UITaxRate"] = rate,
            ["UITaxDue"] = Line("5A") + Line("5B"),
            ["Interest"] = Line("6A"),
            ["LateFilingPenalty"] = Line("6B"),
            ["Underpayment"] = Line("6C"),
            ["Overpayment"] = Line("6D"),
            ["TotUIDue"] = Line("7"),
            ["NumOfEmp"] = Employees("TotMonth{0}Emp", "1"),
            ["EmpDetails"] = List(people, person =>
            {
                var entry = WithAddress(person);

                entry["GrossWages"] = Round(person.InsuredWages);

                return entry;
            }),
        };
    }

    private JsonObject Maine()
    {
        var people = Insured("3", "5");
        var license = Employer.GetTaxBanditsSettings().MaineProcessorLicense;

        if (string.IsNullOrEmpty(license))
        {
            Problems.Add(S["TaxBandits asks for the number of Maine's payroll processor license: enter it on the employer's TaxBandits card. A company without one files the form on ReEmployME."]);
        }
        else if (license.Length != MaineLicenseLength)
        {
            Problems.Add(S["Maine's license number has {0} characters: correct it on the employer's TaxBandits card.", MaineLicenseLength]);
        }

        return new JsonObject
        {
            ["UIIdNumber"] = Account(IncomeTaxCategories.Unemployment),
            ["UITaxRate"] = UnemploymentRate(),
            ["PayrollLicenseNumber"] = license,
            ["IsNoWageReported"] = people.Count == 0,
            ["NumberOfEmployees"] = Employees("TotalMonth{0}Employees", "1"),
            ["TotalGrossWages"] = Line("3"),
            ["TotalTaxableWages"] = Line("5"),
            ["TotalExcessWages"] = Line("4"),
            ["UITaxDue"] = Line("6b"),
            ["CSSFRate"] = Filing.Boxes.GetValueOrDefault("7a"),
            ["UPAFRate"] = Filing.Boxes.GetValueOrDefault("7c"),
            ["CSSFDue"] = Line("7b"),
            ["UPAFDue"] = Line("7d"),
            ["TotUITaxDue"] = Line("8"),
            ["EmployeeDetails"] = List(people, person =>
            {
                var entry = WithAddress(person);

                AddWages(entry, person);
                entry["IsMonth1"] = person.Wage?.Month1 == true;
                entry["IsMonth2"] = person.Wage?.Month2 == true;
                entry["IsMonth3"] = person.Wage?.Month3 == true;

                return entry;
            }),
        };
    }

    private JsonObject Pennsylvania()
    {
        var people = Insured("2", "4");

        if (people.Exists(person => person.CreditWeeks is null))
        {
            Problems.Add(S["The form doesn't say what someone earns in a credit week. Run the recipe 'Payroll tax forms: Pennsylvania' again."]);
        }

        return new JsonObject
        {
            ["UIIdNumber"] = Account(IncomeTaxCategories.Unemployment),
            ["UITaxRate"] = RateText(UnemploymentRate()),
            ["IsNoWageReported"] = people.Count == 0,
            ["NumberOfEmployees"] = Employees("TotalMonth{0}Employees", "1"),
            ["TotalGrossWages"] = Line("2"),
            ["EmployeeUITaxDue"] = Text(Line("3")),
            ["TotalTaxableWages"] = Line("4"),
            ["EmployerUITaxDue"] = Text(Line("5")),
            ["UITaxDue"] = Line("6"),
            ["Interest"] = Line("7"),
            ["Penalty"] = Line("8"),
            ["TotalUITaxDue"] = Line("9"),
            ["EmployeeDetails"] = List(people, person =>
            {
                var entry = Person(person, Sequence, needsAddress: false);

                AddWages(entry, person);
                entry["NumberOfCreditWeeks"] = person.CreditWeeks ?? 0;

                return entry;
            }),
        };
    }

    private JsonObject Vermont()
    {
        var people = Insured("10", "12");

        foreach (var person in people.Where(person => person.Profile is { Gender: PayProfileGender.Unspecified }))
        {
            Problems.Add(S["{0} has no gender on the pay profile: Vermont asks for it.", person.Name]);
        }

        return new JsonObject
        {
            ["UIIdNumber"] = Account(IncomeTaxCategories.Unemployment),
            ["UITaxRate"] = RateText(UnemploymentRate()),
            ["IsNoWageReported"] = people.Count == 0,
            ["IsNoEmployee"] = people.Count == 0,
            ["IsOwnershipChanges"] = false,
            ["IsPermanentlyClosed"] = false,
            ["IsPayrollProviderChanged"] = false,
            ["NumberOfEmployees"] = Employees("TotalMonth{0}Employees", "8"),
            ["TotalGrossWages"] = Line("10"),
            ["TotalTaxableWages"] = Line("12"),
            ["TotalExcessWages"] = Line("11"),
            ["UITaxDue"] = Line("13"),
            ["CreditAmount"] = Line("14"),
            ["TotalUITaxDue"] = Line("15"),
            ["EmployeeDetails"] = List(people, person =>
            {
                var entry = Person(person, Sequence, needsAddress: false);

                entry["GrossWages"] = Round(person.InsuredWages);
                entry["Gender"] = person.Profile is { Gender: not PayProfileGender.Unspecified } profile ? profile.Gender.ToString() : null;
                entry["EmploymentType"] = person.HourlyRate is null ? "Salaried" : "Hourly";

                // It takes neither of someone paid a salary.
                if (person.HourlyRate is { } rate)
                {
                    entry["HourlyRate"] = Round(rate);
                    entry["NumberOfHoursWorked"] = Round(person.Wage?.Hours ?? 0);
                }

                return entry;
            }),
        };
    }

    // Who has wages the state's insurance counts, which have to add up to the form.
    private List<TaxBanditsStatePerson> Insured(string gross, string taxable)
    {
        var people = Detail.People.Where(person => person.InsuredWages != 0 || person.TaxableWages != 0).ToList();

        RequirePeople(people.Sum(person => person.InsuredWages), gross);
        RequirePeople(people.Sum(person => person.TaxableWages), taxable);

        return people;
    }

    private JsonObject Employees(string name, string line)
        => Monthly(name, month => Count(string.Create(CultureInfo.InvariantCulture, $"{line}.{month}")));

    private JsonObject WithAddress(TaxBanditsStatePerson person)
    {
        var entry = Person(person, Sequence);

        entry["Address"] = TaxBanditsBusinessWriter.StateAddress(person.Profile?.HomeAddress);

        return entry;
    }

    private static void AddWages(JsonObject entry, TaxBanditsStatePerson person)
    {
        entry["GrossWages"] = Round(person.InsuredWages);
        entry["TaxableWages"] = Round(person.TaxableWages);
        entry["ExcessWages"] = Round(person.InsuredWages - person.TaxableWages);
    }

    // No list at all when there is no one: the form says so beside it.
    private static JsonArray List(List<TaxBanditsStatePerson> people, Func<TaxBanditsStatePerson, JsonObject> write)
        => people.Count == 0 ? null : new JsonArray([.. people.Select(person => (JsonNode)write(person))]);

    private static string Text(decimal amount)
        => amount.ToString("0.00", CultureInfo.InvariantCulture);
}
