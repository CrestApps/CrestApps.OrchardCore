using System.Globalization;
using System.Text;
using CrestApps.OrchardCore.Tabular;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// Writes Forms 1099-NEC as the CSV file a person uploads to the Internal Revenue Service's IRIS Taxpayer Portal, by the
/// template formatting guidelines the Service publishes for each tax year. A year without a layout on record is
/// refused, and so is a value the file can't hold: nothing is guessed or cut. The header names are the guidelines' field
/// names: the template with the portal's own header is given only to a signed-in person.
/// </summary>
public static class IrisContractorCsv
{
    private static readonly Dictionary<string, Func<Form, string>> _facts = new(StringComparer.Ordinal)
    {
        ["form.year"] = form => form.Contractor.Year.ToString(CultureInfo.InvariantCulture),
        ["payer.tin"] = form => form.PayerTin,
        ["payer.name1"] = form => form.PayerName[0],
        ["payer.name2"] = form => form.PayerName[1],
        ["payer.address1"] = form => form.PayerAddress.Line1,
        ["payer.address2"] = form => form.PayerAddress.Line2,
        ["payer.city"] = form => form.PayerAddress.City,
        ["payer.state"] = form => form.PayerAddress.State,
        ["payer.zip"] = form => form.PayerAddress.Zip,
        ["payer.phone"] = form => form.PayerPhone,
        ["recipient.tin"] = form => form.Contractor.TaxId.Trim(),
        ["recipient.name1"] = form => form.IsBusiness ? form.BusinessName[0] : null,
        ["recipient.name2"] = form => form.IsBusiness ? form.BusinessName[1] : null,
        ["recipient.first"] = form => form.PersonName.First,
        ["recipient.middle"] = form => form.PersonName.Middle,
        ["recipient.last"] = form => form.PersonName.Last,
        ["recipient.suffix"] = form => form.PersonName.Suffix,
        ["recipient.address1"] = form => form.Address.Line1,
        ["recipient.address2"] = form => form.Address.Line2,
        ["recipient.city"] = form => form.Address.City,
        ["recipient.state"] = form => form.Address.State,
        ["recipient.zip"] = form => form.Address.Zip,
        ["form.compensation"] = form => Money(form.Contractor.Compensation),
        ["form.withheld"] = form => Money(form.Contractor.Withheld),
    };

    /// <summary>
    /// Gets whether a column can hold a fact.
    /// </summary>
    /// <param name="key">The fact, such as payer.tin.</param>
    /// <returns><see langword="true"/> when it can.</returns>
    public static bool IsKnown(string key)
        => key is not null && _facts.ContainsKey(key);

    /// <summary>
    /// Finds why the file can't be written.
    /// </summary>
    /// <param name="layout">The layout of the tax year, or <see langword="null"/> when there is none.</param>
    /// <param name="year">The tax year.</param>
    /// <param name="contractors">The contractors.</param>
    /// <returns>The problems, one each, or none.</returns>
    public static IReadOnlyList<string> Validate(IrisContractorLayout layout, int year, IReadOnlyList<IrisContractor> contractors)
    {
        ArgumentNullException.ThrowIfNull(contractors);

        var problems = new List<string>();

        if (layout is null)
        {
            return [$"This site has no layout of the file for tax year {year}: the Internal Revenue Service publishes a new one for each year. Type the forms on the IRIS Taxpayer Portal, or add the layout of {year} under Payroll, Management, File layouts."];
        }

        if (contractors.Count > layout.MaximumForms)
        {
            problems.Add($"A file holds at most {layout.MaximumForms} forms, and there are {contractors.Count}: filter the records by employer or by name and make several files.");
        }

        foreach (var contractor in contractors)
        {
            Read(layout, contractor, problems);
        }

        return problems;
    }

    /// <summary>
    /// Writes the file.
    /// </summary>
    /// <param name="layout">The layout of the tax year, or <see langword="null"/> when there is none.</param>
    /// <param name="year">The tax year.</param>
    /// <param name="contractors">The contractors, all of that year.</param>
    /// <returns>The header and a line for each contractor.</returns>
    /// <exception cref="InvalidOperationException">When <see cref="Validate"/> finds a problem.</exception>
    public static string Write(IrisContractorLayout layout, int year, IReadOnlyList<IrisContractor> contractors)
    {
        var problems = Validate(layout, year, contractors);

        if (problems.Count > 0)
        {
            throw new InvalidOperationException("The IRIS file of Forms 1099-NEC can't be made: " + string.Join(" ", problems));
        }

        var columns = layout.Columns;
        var file = new StringBuilder();

        file.AppendJoin(',', columns.Select(column => Quote(column.Name))).Append("\r\n");

        foreach (var contractor in contractors)
        {
            var form = Read(layout, contractor, []);

            file.AppendJoin(',', columns.Select(column => Quote(Text(column, form)))).Append("\r\n");
        }

        return file.ToString();
    }

    private static string Text(IrisContractorColumn column, Form form)
        => !string.IsNullOrEmpty(column.Key) ? _facts[column.Key](form)
            : !string.IsNullOrEmpty(column.When) && _facts[column.When](form) is null ? null
            : !form.IsBusiness && column.PersonValue is not null ? column.PersonValue
            : column.Value;

    private static Form Read(IrisContractorLayout layout, IrisContractor contractor, List<string> problems)
    {
        var who = $"{contractor.Name} ({contractor.StaffMemberId})";

        void Problem(string text)
        {
            if (!problems.Contains(text))
            {
                problems.Add(text);
            }
        }

        var payer = contractor.PayerName ?? string.Empty;
        var ein = Digits(contractor.PayerEin);

        if (ein.Length != 9)
        {
            Problem($"{payer} needs its nine-digit employer identification number.");
        }

        var isBusiness = IsPattern(contractor.TaxId, 2, 7);

        if (!isBusiness && !IsPattern(contractor.TaxId, 3, 2, 4))
        {
            Problem(string.IsNullOrWhiteSpace(contractor.TaxId)
                ? $"{who} has no tax id you may see: the user who published the pipeline needs View tax ids for the employer, and the contractor a tax id on their pay profile."
                : $"The tax id of {who} has to be typed on their pay profile with its dashes, 12-3456789 for a business or 123-45-6789 for a person, because the form asks which it is.");
        }

        // A number that begins with 9 is never a social security number, and the form asks which kind it is.
        if (!isBusiness && contractor.TaxId?.TrimStart().StartsWith('9') == true)
        {
            Problem($"The tax id of {who} begins with 9, so it is an individual or adoption taxpayer identification number: type the form on the IRIS Taxpayer Portal and choose its kind there.");
        }

        if (contractor.Corrects)
        {
            Problem($"The form of {who} corrects one already filed: correct it on the IRIS Taxpayer Portal, under View Submitted Forms, not with a file.");
        }

        if (contractor.Compensation < 0 || contractor.Withheld < 0)
        {
            Problem($"{who} has an amount below zero, which the form can't report.");
        }

        if (contractor.Compensation == 0)
        {
            Problem($"{who} has nothing in box 1.");
        }

        var person = isBusiness ? default : PersonName(contractor.Name);

        if (!isBusiness && (person.First is null || person.Last is null || new[] { person.First, person.Middle, person.Last }.Any(part => part?.Length > layout.PersonNameLength)))
        {
            Problem($"{who} needs a first and a last name of at most {layout.PersonNameLength} characters each.");
        }

        var phone = Digits(contractor.PayerPhone);

        return new Form(
            contractor,
            isBusiness,
            ein.Length == 9 ? $"{ein[..2]}-{ein[2..]}" : null,
            Lines(Clean(payer, "-#()&'"), layout.NameLength, $"The name of {payer}", Problem),
            phone.Length == 11 && phone[0] == '1' ? phone[1..] : phone.Length == 10 ? phone : null,
            Address(layout, contractor.PayerAddress, payer, Problem),
            isBusiness ? Lines(Clean(contractor.Name, "-#()&'"), layout.NameLength, $"The name of {who}", Problem) : [null, null],
            person,
            Address(layout, contractor.Address, who, Problem));
    }

    private static IrisAddress Address(IrisContractorLayout layout, IrisAddress address, string who, Action<string> problem)
    {
        address ??= new IrisAddress(null, null, null, null, null, null);

        if (!string.IsNullOrWhiteSpace(address.Country) && !string.Equals(address.Country.Trim(), "US", StringComparison.OrdinalIgnoreCase))
        {
            problem($"{who} has an address outside the United States: type the form on the IRIS Taxpayer Portal.");
        }

        var line1 = Clean(address.Line1, "-/");
        var line2 = Clean(address.Line2, "-/");
        var lines = line2.Length == 0 ? Lines(line1, layout.AddressLength, $"The address of {who}", problem) : [line1, line2];
        var city = Clean((address.City ?? string.Empty).Replace('-', ' '), string.Empty, digits: false);
        var state = (address.State ?? string.Empty).Trim().ToUpperInvariant();
        var zip = Digits(address.Zip);

        if (line1.Length == 0 || city.Length == 0 || state.Length != 2 || !state.All(char.IsAsciiLetter) || zip.Length is not (5 or 9 or 12))
        {
            problem($"{who} needs a street address, a city, a two-letter state and a ZIP code.");
        }

        if (lines.Any(line => line?.Length > layout.AddressLength) || city.Length > layout.CityLength)
        {
            problem($"The address of {who} is too long: at most {layout.AddressLength} characters a line and {layout.CityLength} for the city.");
        }

        return new IrisAddress(lines[0], lines[1], city, state, zip, "US");
    }

    // One line, or two broken at a space when it is too long.
    private static string[] Lines(string text, int length, string what, Action<string> problem)
    {
        if (text.Length <= length)
        {
            return [text, null];
        }

        var at = text.LastIndexOf(' ', length);

        if (at <= 0 || text.Length - at - 1 > length)
        {
            problem($"{what} is too long: it takes two lines of {length} characters at most.");

            return [text[..length], null];
        }

        return [text[..at], text[(at + 1)..]];
    }

    private static (string First, string Middle, string Last, string Suffix) PersonName(string name)
    {
        var (first, middle, last, suffix) = PersonNames.Split(name);

        return (Part(first), Part(middle), Part(last), suffix);

        static string Part(string value)
            => Clean(value, "-", digits: false) is { Length: > 0 } cleaned ? cleaned : null;
    }

    // Letters without their accents, digits, single spaces and the characters the field allows; the rest is left out.
    private static string Clean(string value, string allowed, bool digits = true)
    {
        var kept = new StringBuilder();

        foreach (var character in (value ?? string.Empty).Normalize(NormalizationForm.FormD))
        {
            if (char.IsAsciiLetter(character) || (digits && char.IsAsciiDigit(character)) || allowed.Contains(character, StringComparison.Ordinal))
            {
                kept.Append(character);
            }
            else if (char.IsWhiteSpace(character))
            {
                kept.Append(' ');
            }
        }

        return string.Join(' ', kept.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    private static bool IsPattern(string value, params int[] groups)
    {
        var parts = (value ?? string.Empty).Trim().Split('-');

        return parts.Length == groups.Length && parts.Zip(groups).All(pair => pair.First.Length == pair.Second && pair.First.All(char.IsAsciiDigit));
    }

    private static string Digits(string value)
        => new([.. (value ?? string.Empty).Where(char.IsAsciiDigit)]);

    // "Ensure there are no money amount cells reporting $0.00. These should be left blank."
    private static string Money(decimal amount)
        => amount == 0 ? null : amount.ToString("0.00", CultureInfo.InvariantCulture);

    private static string Quote(string value)
        => CsvWriter.Escape(value);

    private sealed record Form(
        IrisContractor Contractor,
        bool IsBusiness,
        string PayerTin,
        string[] PayerName,
        string PayerPhone,
        IrisAddress PayerAddress,
        string[] BusinessName,
        (string First, string Middle, string Last, string Suffix) PersonName,
        IrisAddress Address);
}
