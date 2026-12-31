using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// Writes a state's file of Forms W-2: the EFW2 records with an RS record for each person, by the state's layout in
/// <see cref="StateW2Layouts"/>. A fact the state asks for and the site doesn't have is refused with a message.
/// </summary>
public static class StateW2File
{
    /// <summary>
    /// Writes the file.
    /// </summary>
    /// <param name="layout">The state's layout.</param>
    /// <param name="submitter">The submitter.</param>
    /// <param name="employers">The employers.</param>
    /// <param name="year">The tax year.</param>
    /// <returns>The file, or an empty text when nobody is filed.</returns>
    /// <exception cref="InvalidOperationException">When a fact is missing or doesn't fit.</exception>
    public static string Write(StateW2Layout layout, Efw2Submitter submitter, IReadOnlyList<StateW2Employer> employers, int year)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(submitter);
        ArgumentNullException.ThrowIfNull(employers);

        var filed = employers
            .Where(employer => layout.OnlyWithheld != "Employer" || employer.People.Any(person => person.Tax != 0))
            .Select(employer => layout.OnlyWithheld == "Person" ? employer with { People = [.. employer.People.Where(person => person.Tax != 0)] } : employer)
            .Where(employer => employer.People.Count > 0)
            .ToList();

        if (filed.Count == 0)
        {
            return string.Empty;
        }

        var problems = new List<string>();
        var records = new List<string>();
        var everyone = new List<Scope>();

        void Add(string identifier, Func<string> write)
        {
            if (layout.Records.Contains(identifier))
            {
                records.Add(write());
            }
        }

        Add("RA", () => UnitedStatesEfw2.Submitter(submitter));

        foreach (var employer in filed)
        {
            if (UnitedStatesEfw2.Digits(employer.Employer.Ein).Length != 9)
            {
                problems.Add($"{employer.Employer.Name} needs its nine-digit employer identification number.");
            }

            var account = Account(layout, employer, problems);
            var people = employer.People.Select(person => new Scope(layout, employer, account, year, [Checked(layout, person, problems)])).ToList();
            var total = new Scope(layout, employer, account, year, [.. people.SelectMany(scope => scope.People)]);

            everyone.AddRange(people);
            Add("RE", () => UnitedStatesEfw2.Employer(employer.Employer, year));

            foreach (var scope in people)
            {
                Add("RW", () => UnitedStatesEfw2.Employee(scope.People[0].Person));
                Add("RS", () => State(scope, problems));
            }

            Add("RT", () => layout.TotalFields.Count > 0 ? Own("RT", layout.TotalFields, total, problems) : UnitedStatesEfw2.Total([.. total.People.Select(person => person.Person)]));
            Add("RV", () => Own("RV", layout.ReturnFields, total, problems));
        }

        Add("RF", () =>
        {
            if (layout.FinalFields.Count > 0)
            {
                return Own("RF", layout.FinalFields, everyone[0] with { People = [.. everyone.SelectMany(scope => scope.People)] }, problems);
            }

            var final = UnitedStatesEfw2.Blank("RF");

            UnitedStatesEfw2.Set(final, 8, 9, everyone.Count.ToString(CultureInfo.InvariantCulture), numeric: true);

            return new string(final);
        });

        if (problems.Count > 0)
        {
            throw new InvalidOperationException($"The W-2 file of {layout.Name} can't be made: {string.Join(" ", problems.Distinct(StringComparer.Ordinal))}");
        }

        return string.Join(layout.LineEnd, records) + (layout.LastLineEnd ? layout.LineEnd : string.Empty);
    }

    // The account number as the state writes it.
    private static string Account(StateW2Layout layout, StateW2Employer employer, List<string> problems)
    {
        var typed = new string([.. (employer.AccountId ?? string.Empty).Where(char.IsAsciiLetterOrDigit)]).ToUpperInvariant();

        if (typed.Length == 0)
        {
            if (!layout.Account.WhenWithheld || employer.People.Any(person => person.Tax != 0))
            {
                problems.Add($"{employer.Employer.Name} has no account number with {layout.Name}: type it in the employer's tax registrations.");
            }

            return null;
        }

        var match = Regex.Match(typed, layout.Account.Pattern ?? $"^.{{1,{layout.Account.Length}}}$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

        if (!match.Success)
        {
            problems.Add($"The account number of {employer.Employer.Name} with {layout.Name} is {employer.AccountId}, and the state wants {layout.Account.Hint ?? $"at most {layout.Account.Length} characters"}: correct it in the employer's tax registrations.");

            return null;
        }

        return match.Groups[layout.Account.Group].Value;
    }

    private static StateW2Person Checked(StateW2Layout layout, StateW2Person person, List<string> problems)
    {
        // Never 000 or 666, and a number that begins with 9 is a taxpayer's, not a social security number.
        var ssn = UnitedStatesEfw2.Digits(person.Person.Ssn);

        if (ssn.Length != 9 || ssn[0] == '9' || ssn.StartsWith("000", StringComparison.Ordinal) || ssn.StartsWith("666", StringComparison.Ordinal))
        {
            problems.Add($"Staff member {person.StaffMemberId} needs a social security number.");
        }

        if (string.IsNullOrWhiteSpace(person.Person.LastName))
        {
            problems.Add($"Staff member {person.StaffMemberId} needs a name.");
        }

        if (person.Taxes is null && layout.ReadsTaxes)
        {
            problems.Add($"The wage statement of staff member {person.StaffMemberId} was prepared before each state tax was kept on it, and {layout.Name} asks for them: prepare the filing again.");
        }

        var income = string.IsNullOrEmpty(layout.IncomeTax) ? null : person.Taxes?.Where(tax => Is(tax, layout.IncomeTax)).ToList();

        if (income is not null)
        {
            person = person with { Wages = income.Sum(tax => tax.Wages), Tax = income.Sum(tax => tax.Tax) };
        }

        if (person.Wages < 0 || person.Tax < 0)
        {
            problems.Add($"Staff member {person.StaffMemberId} has an amount below zero, which the file has no sign for.");
        }

        var localities = (person.Localities ?? []).Where(local => string.Equals(local.Jurisdiction, layout.Locality, StringComparison.OrdinalIgnoreCase)).ToList();

        if (localities.Count > 1)
        {
            problems.Add($"Staff member {person.StaffMemberId} has {localities.Count} localities ({string.Join(", ", localities.Select(local => local.Name))}), and the file holds one: file their statement on the state's own site.");
        }

        if (localities.Any(local => string.IsNullOrEmpty(local.LocalCode)))
        {
            problems.Add($"The local tax of staff member {person.StaffMemberId} has no locality code: prepare the filing again, and check the code on their certificate.");
        }

        return person with { Localities = localities };
    }

    // The Social Security Administration's RS record (Publication 42-007, tax year 2025), without the unemployment
    // fields, then the state's own fields over it.
    private static string State(Scope scope, List<string> problems)
    {
        var (layout, person) = (scope.Layout, scope.People[0]);
        var record = UnitedStatesEfw2.Blank("RS");
        var (names, address) = (person.Person, person.Person.Address ?? Efw2Address.Empty);

        UnitedStatesEfw2.Set(record, 3, 2, layout.Code);
        UnitedStatesEfw2.Set(record, 10, 9, UnitedStatesEfw2.Digits(names.Ssn), numeric: true);
        UnitedStatesEfw2.Set(record, 19, 15, names.FirstName);
        UnitedStatesEfw2.Set(record, 34, 15, names.MiddleName);
        UnitedStatesEfw2.Set(record, 49, 20, names.LastName);
        UnitedStatesEfw2.Set(record, 69, 4, names.Suffix);
        UnitedStatesEfw2.Set(record, 73, 22, address.Location);
        UnitedStatesEfw2.Set(record, 95, 22, address.Delivery);
        UnitedStatesEfw2.Set(record, 117, 22, address.City);
        UnitedStatesEfw2.Set(record, 139, 2, address.State);
        UnitedStatesEfw2.Set(record, 141, 5, address.Zip);
        UnitedStatesEfw2.Set(record, 146, 4, address.ZipExtension);
        UnitedStatesEfw2.Set(record, 274, 2, layout.Code);

        foreach (var field in new[]
        {
            new StateW2Field { Start = 248, Length = layout.Account.Length, Value = "@Account", Zeros = layout.Account.Zeros },
            new StateW2Field { Start = 276, Length = 11, Value = "@Wages" },
            new StateW2Field { Start = 287, Length = 11, Value = "@Tax" },
        }.Concat(layout.Fields))
        {
            Put(record, field, scope, problems);
        }

        return new string(record);
    }

    private static string Own(string identifier, IEnumerable<StateW2Field> fields, Scope scope, List<string> problems)
    {
        var record = UnitedStatesEfw2.Blank(identifier);

        foreach (var field in fields)
        {
            Put(record, field, scope, problems);
        }

        return new string(record);
    }

    private static void Put(char[] record, StateW2Field field, Scope scope, List<string> problems)
    {
        var (value, isNumber) = Value(field.Value, scope);

        if (isNumber && value.Length > field.Length)
        {
            problems.Add($"{scope.Employer.Employer.Name} has an amount of {value} cents in positions {field.Start} to {field.Start + field.Length - 1}, which take {field.Length} digits.");
        }

        UnitedStatesEfw2.Set(record, field.Start, field.Length, value, numeric: isNumber || (field.Zeros && !string.IsNullOrEmpty(value)));
    }

    private static (string Value, bool IsNumber) Value(string token, Scope scope)
    {
        if (string.IsNullOrEmpty(token) || token[0] != '@')
        {
            return (token, false);
        }

        var parts = token[1..].Split(':', 2);
        var argument = parts.Length > 1 ? parts[1] : null;
        var people = scope.People;
        var local = people[0].Localities is [var first, ..] ? first : null;

        decimal Box(string box)
            => people.Sum(person => person.Person.Boxes.GetValueOrDefault(box));

        IEnumerable<PayrollFilingTaxAmount> Taxes()
            => people.SelectMany(person => person.Taxes ?? []).Where(tax => argument.Split(',').Any(code => Is(tax, code)));

        (string, bool) Amount(decimal amount)
            => (((long)Math.Round(amount * 100, MidpointRounding.AwayFromZero)).ToString(CultureInfo.InvariantCulture), true);

        return parts[0] switch
        {
            "Account" => (scope.Account, false),
            "Ein" => (UnitedStatesEfw2.Digits(scope.Employer.Employer.Ein), false),
            "EmployerName" => (scope.Employer.Employer.Name, false),
            "Year" => (scope.Year.ToString(CultureInfo.InvariantCulture), false),
            "YearEnd" => ($"12/31/{scope.Year.ToString(CultureInfo.InvariantCulture)}", false),
            "Period" => ($"12{scope.Year.ToString(CultureInfo.InvariantCulture)}", false),
            "Count" => (people.Count.ToString(CultureInfo.InvariantCulture), true),
            "Wages" => Amount(people.Sum(person => person.Wages)),
            "Tax" when argument is null => Amount(people.Sum(person => person.Tax)),
            "Tax" => Amount(Taxes().Sum(tax => tax.Tax)),
            "TaxWages" => Amount(Taxes().Sum(tax => tax.Wages)),
            "FederalWages" => Amount(Box("1")),
            "FederalTax" => Amount(Box("2")),
            "LocalCode" => (local?.LocalCode, false),
            "LocalCodeRight" => (local?.LocalCode?.PadLeft(7), false),
            "LocalType" => (local is null ? null : argument, false),
            "LocalWages" => Amount(local?.Wages ?? 0),
            "LocalTax" => Amount(local?.Tax ?? 0),
            "Plan" => (scope.Employer.PrivatePlans?.ContainsKey(argument) == true ? "P" : null, false),
            "PlanNumber" => (scope.Employer.PrivatePlans?.GetValueOrDefault(argument), false),
            "RetirementPlan" => (UnitedStatesEfw2.RetirementPlanCodes.Any(code => Box(code) > 0) ? "P" : null, false),
            "Deferral" => (Box("12D") > 0 ? "D" : null, false),
            "DeferralAmount" => Amount(Box("12D")),
            _ => throw new InvalidOperationException($"The value {token} of a state's W-2 file is unknown."),
        };
    }

    private static bool Is(PayrollFilingTaxAmount tax, string code)
        => string.Equals(tax.TaxCode, code, StringComparison.OrdinalIgnoreCase);

    private sealed record Scope(StateW2Layout Layout, StateW2Employer Employer, string Account, int Year, IReadOnlyList<StateW2Person> People);
}
