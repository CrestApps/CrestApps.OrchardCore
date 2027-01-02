using System.Globalization;
using System.Text;
using CrestApps.OrchardCore.Tabular;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates.WageFiles;

/// <summary>
/// Writes a state's quarterly wage file by its <see cref="StateWageFileLayout"/>. What a file needs and the report
/// doesn't have, and what it has no place for, is refused with every problem named, and never guessed or left out.
/// </summary>
public static class StateWageFileWriter
{
    private const string LineEnd = "\r\n";

    /// <summary>
    /// Writes a file.
    /// </summary>
    /// <param name="layout">The layout.</param>
    /// <param name="report">The report.</param>
    /// <returns>The file's text and the number of people in it.</returns>
    /// <exception cref="InvalidOperationException">The report can't be written; the message lists why.</exception>
    public static (string Text, int People) Write(StateWageFileLayout layout, StateWageReport report)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(report);

        var problems = new List<string>();
        var employers = report.Employers.Select(employer => (Employer: employer, People: (IReadOnlyList<StateWagePerson>)[.. employer.People.Where(person => IsReported(layout, person))])).ToList();
        var people = employers.Sum(entry => entry.People.Count);

        if (layout.OneEmployer && employers.Count > 1)
        {
            problems.Add($"a file of {layout.Id} holds one employer, and there are {employers.Count}: filter the data to one");
        }

        if (layout.MaximumPeople > 0 && people > layout.MaximumPeople)
        {
            problems.Add($"a file of {layout.Id} holds {layout.MaximumPeople} people, and there are {people}");
        }

        var file = new StringBuilder();
        var last = layout.Records.ToList().FindLastIndex(record => record.Level != StateWageFileRecord.File);

        if (layout.Header)
        {
            file.Append(string.Join(',', layout.Records[0].Columns.Select(Quoted))).Append(LineEnd);
        }

        void Append(StateWageFileRecord record, StateWageEmployer employer, IReadOnlyList<StateWagePerson> group, StateWagePerson person)
            => file.Append(Line(layout, record, new Scope(report, employers.Count, employer, group, person), problems)).Append(LineEnd);

        void AppendFile(IEnumerable<StateWageFileRecord> records)
        {
            foreach (var record in records.Where(record => record.Level == StateWageFileRecord.File && employers.Count > 0))
            {
                Append(record, employers[0].Employer, [.. employers.SelectMany(entry => entry.People)], null);
            }
        }

        AppendFile(layout.Records.Take(last));

        foreach (var (employer, group) in employers)
        {
            foreach (var record in layout.Records)
            {
                if (record.Level == StateWageFileRecord.Employer)
                {
                    Append(record, employer, group, null);
                }
                else if (record.Level == StateWageFileRecord.Person)
                {
                    foreach (var person in group)
                    {
                        Append(record, employer, group, person);
                    }
                }
            }
        }

        AppendFile(layout.Records.Skip(last + 1));

        return problems.Count == 0
            ? (file.ToString(), people)
            : throw new InvalidOperationException($"The wage file of {layout.Id} can't be written: {string.Join("; ", problems.Distinct(StringComparer.Ordinal))}.");
    }

    // A person with nothing to report in the quarter is left out.
    private static bool IsReported(StateWageFileLayout layout, StateWagePerson person)
        => layout.Records
            .Where(record => record.Level == StateWageFileRecord.Person)
            .SelectMany(record => record.Fields)
            .Any(field => field.Key switch
            {
                "wages.total" => person.Wages != 0,
                "wages.taxable" => person.TaxableWages != 0,
                "incomeTax.wages" => person.IncomeTaxWages != 0,
                "incomeTax.withheld" => person.IncomeTaxWithheld != 0,
                "incomeTax.city" => person.CityTaxes.GetValueOrDefault(field.Format) != 0,
                _ => false,
            });

    private static string Line(StateWageFileLayout layout, StateWageFileRecord record, Scope scope, List<string> problems)
    {
        var csv = layout.Kind == StateWageFileLayout.Csv;

        if (csv)
        {
            var columns = new string[record.Columns.Count];

            foreach (var field in record.Fields)
            {
                columns[field.Start - 1] = Quoted(field.Value ?? (field.Key is null ? string.Empty : Text(layout, field, scope, csv, problems)));
            }

            return string.Join(',', columns);
        }

        var line = new string(' ', record.Length).ToCharArray();

        foreach (var field in record.Fields)
        {
            var text = field.Value ?? Text(layout, field, scope, csv, problems);

            text.AsSpan(0, Math.Min(text.Length, field.Length)).CopyTo(line.AsSpan(field.Start - 1));
        }

        return new string(line);
    }

    private static string Text(StateWageFileLayout layout, StateWageFileField field, Scope scope, bool csv, List<string> problems)
        => new FieldText(layout, field, scope, csv, problems).Read();

    // The text of one field. What can't be written is added to the problems, and the field is left empty.
    private sealed class FieldText(StateWageFileLayout layout, StateWageFileField field, Scope scope, bool csv, List<string> problems)
    {
        private readonly StateWageReport _report = scope.Report;
        private readonly StateWageEmployer _employer = scope.Employer;
        private readonly StateWagePerson _person = scope.Person;
        private readonly IReadOnlyList<StateWagePerson> _people = scope.Person is null ? scope.People : [scope.Person];

        public string Read()
            => OfEmployer();

        // The employer and its contact.
        private string OfEmployer()
        {
            var zip = new string([.. (_employer?.Zip ?? string.Empty).Where(char.IsAsciiDigit)]);

            switch (field.Key)
            {
                case "employer.name":
                    return Written(Required(_employer.Name, "name"), layout.TextCharacters);
                case "employer.street":
                    return Written(Required(_employer.Street, "address"), layout.TextCharacters);
                case "employer.city":
                    return Written(Required(_employer.City, "city in its address"), layout.TextCharacters);
                case "employer.state":
                    return _employer.State is { Length: 2 } ? _employer.State.ToUpperInvariant() : Problem($"the address of the employer {_employer.Name} needs its state as two letters");
                case "employer.zip":
                    return zip.Length is not (5 or 9) ? Problem($"the address of the employer {_employer.Name} needs a ZIP code") : field.Format == "zip9" ? zip.PadRight(9, '9') : zip[..5];
                case "employer.zipExtension":
                    return zip.Length == 9 ? "-" + zip[5..] : string.Empty;
                case "employer.ein":
                    return Digits(_employer.Ein, 9, $"the EIN of the employer {_employer.Name}");
                case "employer.account":
                    return Digits(_employer.Account, field.Length, $"the account number of the employer {_employer.Name} for unemployment in {layout.State}");
                case "employer.naics":
                    return Digits(_employer.Naics, 6, $"the industry code (NAICS) of the employer {_employer.Name}");
                case "employer.county":
                    return Digits(_employer.County, 3, $"the county code of the employer {_employer.Name}");
                case "employer.outsideCounty":
                    return Number(_employer.OutsideCounty);
                case "employer.rate":
                    return _employer.Rate is { } percent ? (percent / 100).ToString(".00000", CultureInfo.InvariantCulture) : Problem($"the employer {_employer.Name} has no unemployment tax rate for {layout.State}");
                case "employer.taxDue":
                    return TaxDue();
                case "contact.name":
                    return Written(Required(_employer.ContactName, "contact name"), layout.TextCharacters);
                case "contact.phone":
                    return Digits(_employer.ContactPhone, 10, $"the contact phone of the employer {_employer.Name}");
                case "contact.email":
                    return _employer.ContactEmail?.Length > field.Length ? Problem($"the contact email of the employer {_employer.Name} is longer than {field.Length} characters") : Required(_employer.ContactEmail, "contact email");
                default:
                    return OfPeriod();
            }
        }

        // The quarter and the day the file is written.
        private string OfPeriod()
        {
            switch (field.Key)
            {
                case "period.year":
                    return _report.Year.ToString("0000", CultureInfo.InvariantCulture);
                case "period.quarter":
                    return _report.Quarter.ToString("00", CultureInfo.InvariantCulture);
                case "period.lastMonth":
                    return _report.LastMonth.ToString("00", CultureInfo.InvariantCulture);
                case "period.monthYear":
                    return _report.LastMonth.ToString("00", CultureInfo.InvariantCulture) + _report.Year.ToString("0000", CultureInfo.InvariantCulture);
                case "period.yearMonth":
                    return _report.Year.ToString("0000", CultureInfo.InvariantCulture) + _report.LastMonth.ToString("00", CultureInfo.InvariantCulture);
                case "file.dateMonthFirst":
                    return _report.CreatedOn.ToString("MMddyyyy", CultureInfo.InvariantCulture);
                case "file.dateYearFirst":
                    return _report.CreatedOn.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
                default:
                    return OfPerson();
            }
        }

        // One person.
        private string OfPerson()
        {
            switch (field.Key)
            {
                case "person.ssn":
                    return Digits(_person.Ssn, 9, $"the social security number of {_person.Reference}");
                case "person.last":
                    return Name(_person.LastName) is { Length: > 0 } surname ? surname : Problem($"{_person.Reference} has no last name");
                case "person.first":
                    return Name(_person.FirstName) is { Length: > 0 } given ? given : Problem($"{_person.Reference} has no first name");
                case "person.middle":
                    return Name(_person.MiddleName);
                case "person.suffix":
                    return Name(_person.Suffix);
                case "person.middleInitial":
                    return Initial(_person.MiddleName);
                case "person.hours":
                    return _person.Hours is { } hours ? layout.MaximumHours > 0 && hours > layout.MaximumHours ? Problem($"{_person.Reference} has more than {layout.MaximumHours} hours in the quarter") : Number((long)Math.Ceiling(hours)) : Problem($"{_person.Reference} has wages and no hours on the pay statements of the quarter");
                case "person.wagePlanCode":
                    return _person.WagePlanCode ?? Problem($"{_person.Reference} has wages for unemployment and none for state disability insurance: set why on the pay profile, under the programs the person is exempt from");
                case "person.careExempt":
                    return _person.CareExempt ? "Y" : "N";
                case "person.birthDate":
                    return _person.BirthDate?.ToString("MMddyyyy", CultureInfo.InvariantCulture) ?? Problem($"the date of birth of {_person.Reference} is missing, or you may not see it");
                case "elsewhere.total":
                    return _person.OtherWages == 0 ? string.Empty : Money(_person.OtherWages);
                case "elsewhere.state":
                    return _person.OtherStates.Count switch
                    {
                        0 => string.Empty,
                        1 => _person.OtherStates[0][3..],
                        _ => Problem($"{_person.Reference} has wages in more than one other state, and the file has a place for one"),
                    };
                case "elsewhere.yearTotal":
                    return Money(_person.OtherWagesOfYear);
                case "elsewhere.yearTaxable":
                    return Money(_person.OtherTaxableWagesOfYear);
                case "elsewhere.yearState":
                    return _person.OtherStatesOfYear.Count switch
                    {
                        0 => layout.State[3..],
                        1 => _person.OtherStatesOfYear[0][3..],
                        _ => "MU",
                    };
                default:
                    return OfAmounts();
            }
        }

        // Counts and amounts: of the person, or of everyone on the record.
        private string OfAmounts()
        {
            switch (field.Key)
            {
                case "person.month1" or "count.month1":
                    return Month(1, member => member.Month1);
                case "person.month2" or "count.month2":
                    return Month(2, member => member.Month2);
                case "person.month3" or "count.month3":
                    return Month(3, member => member.Month3);
                case "wages.total":
                    return Money(_people.Sum(member => member.Wages));
                case "wages.taxable":
                    return Money(_people.Sum(member => member.TaxableWages));
                case "wages.excess":
                    return Money(_people.Sum(member => member.Wages - member.TaxableWages));
                case "incomeTax.wages":
                    return Money(_people.Sum(member => member.IncomeTaxWages));
                case "incomeTax.withheld":
                    return Money(_people.Sum(member => member.IncomeTaxWithheld));
                case "incomeTax.city":
                    return Money(_people.Sum(member => member.CityTaxes.GetValueOrDefault(field.Format)));
                case "federal.wages":
                    return Money(_people.Sum(member => member.FederalWages));
                case "count.people":
                    return Number(_people.Count);
                case "count.employers":
                    return Number(scope.Employers);
                case "count.hasPeople":
                    return _people.Count > 0 ? "1" : "0";
                default:
                    throw new InvalidOperationException($"The layout of {layout.Id} has a field for {field.Key}, which isn't known.");
            }
        }

        private string Problem(string message)
        {
            problems.Add(message);

            return string.Empty;
        }

        private string Required(string value, string what)
            => string.IsNullOrWhiteSpace(value) ? Problem($"the employer {_employer.Name} has no {what}") : value;

        private string Written(string value, string allowed)
        {
            var clean = Clean(value, allowed);

            clean = layout.UpperCase ? clean.ToUpperInvariant() : clean;

            return field.Length > 0 && clean.Length > field.Length ? clean[..field.Length].TrimEnd() : clean;
        }

        // Digits only, and exactly as many as the field takes: a number padded or cut would be another number.
        private string Digits(string value, int length, string what)
        {
            var digits = new string([.. (value ?? string.Empty).Where(char.IsAsciiDigit)]);

            return digits.Length == length ? digits : Problem($"{what} needs {length} digits");
        }

        private string Number(long value)
        {
            var digits = value.ToString(CultureInfo.InvariantCulture);

            if (field.Length > 0 && digits.Length > field.Length)
            {
                return Problem($"{field.Key} doesn't fit in {field.Length} digits");
            }

            return csv ? digits : digits.PadLeft(field.Length, '0');
        }

        private string Money(decimal amount)
        {
            if (amount < 0)
            {
                return Problem($"{(_person is null ? _employer.Name : _person.Reference)} has an amount below zero, which the file has no place for: correct the quarter it was reported in");
            }

            return csv ? amount.ToString("0.00", CultureInfo.InvariantCulture) : Number((long)Math.Round(amount * 100, 0, MidpointRounding.AwayFromZero));
        }

        private string Name(string value)
            => Written(value, layout.NameCharacters);

        private string Initial(string value)
            => Name(value) is { Length: > 0 } name ? name[..1] : string.Empty;

        private string Month(int number, Func<StateWagePerson, bool> worked)
            => _person is null ? Number(_people.Count(worked)) : worked(_person) ? "1" : "0";

        private string TaxDue()
            => _employer.Rate is { } rate ? Money(Math.Round(_people.Sum(member => member.TaxableWages) * rate / 100, 2, MidpointRounding.AwayFromZero)) : Problem($"the employer {_employer.Name} has no unemployment tax rate for {layout.State}");
    }

    // Plain letters without accents, and only the characters the agency takes.
    private static string Clean(string value, string allowed)
    {
        var text = new StringBuilder();

        foreach (var character in (value ?? string.Empty).Replace("ß", "ss", StringComparison.Ordinal).Replace("æ", "ae", StringComparison.Ordinal).Replace("Æ", "Ae", StringComparison.Ordinal).Normalize(NormalizationForm.FormD))
        {
            var plain = character switch
            {
                'ø' => 'o',
                'Ø' => 'O',
                'ł' => 'l',
                'Ł' => 'L',
                'đ' => 'd',
                'Đ' => 'D',
                '\u2019' => '\'',
                _ => character,
            };

            if (char.IsAsciiLetterOrDigit(plain) || allowed.Contains(plain, StringComparison.Ordinal))
            {
                text.Append(plain);
            }
        }

        return text.ToString().Trim();
    }

    private static string Quoted(string value)
        => CsvWriter.Escape(value);

    // What a record is written from: a person, or the people of an employer or of the whole file.
    private sealed record Scope(StateWageReport Report, int Employers, StateWageEmployer Employer, IReadOnlyList<StateWagePerson> People, StateWagePerson Person);
}
