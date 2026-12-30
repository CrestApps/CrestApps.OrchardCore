using System.Globalization;
using System.Text;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// Writes Forms 1099-NEC as the CSV file a person uploads to the Internal Revenue Service's IRIS Taxpayer Portal, by the
/// template formatting guidelines the Service publishes for each tax year. A year whose guidelines aren't here is
/// refused, and so is a value the file can't hold: nothing is guessed or cut. The header names are the guidelines' field
/// names: the template with the portal's own header is given only to a signed-in person.
/// </summary>
public static class IrisContractorCsv
{
    /// <summary>The most forms a file holds (Publication 5717, section 3.5).</summary>
    public const int MaximumForms = 250;

    private const int NameLength = 40;
    private const int PersonNameLength = 20;
    private const int AddressLength = 35;
    private const int CityLength = 40;

    // "1099-NEC Template Formatting Guidelines TY2025", January 14, 2026: columns A to BB. The boxes of Form 1099-NEC
    // changed for 2026, so a later year needs its own guidelines.
    private static readonly (string Name, Func<Form, string> Value)[] _columns2025 =
    [
        ("Form Type", _ => "1099-NEC"),
        ("Tax Year", form => form.Contractor.Year.ToString(CultureInfo.InvariantCulture)),
        ("Payer TIN Type", _ => "EIN"),
        ("Payer Taxpayer ID Number", form => form.PayerTin),
        ("Payer Name Type", _ => "B"),
        ("Payer Business or Entity Name Line 1", form => form.PayerName[0]),
        ("Payer Business or Entity Name Line 2", form => form.PayerName[1]),
        ("Payer First Name", _ => null),
        ("Payer Middle Name", _ => null),
        ("Payer Last Name (Surname)", _ => null),
        ("Payer Suffix", _ => null),
        ("Payer Country", _ => "US"),
        ("Payer Address Line 1", form => form.PayerAddress.Line1),
        ("Payer Address Line 2", form => form.PayerAddress.Line2),
        ("Payer City/Town", form => form.PayerAddress.City),
        ("Payer State/Province/Territory", form => form.PayerAddress.State),
        ("Payer ZIP/Postal Code", form => form.PayerAddress.Zip),
        ("Payer Phone Type", form => form.PayerPhone is null ? null : "D"),
        ("Payer Phone", form => form.PayerPhone),
        ("Recipient TIN Type", form => form.IsBusiness ? "EIN" : "SSN"),
        ("Recipient Taxpayer ID Number", form => form.Contractor.TaxId.Trim()),
        ("Recipient Name Type", form => form.IsBusiness ? "B" : "I"),
        ("Recipient Business or Entity Name Line 1", form => form.IsBusiness ? form.BusinessName[0] : null),
        ("Recipient Business or Entity Name Line 2", form => form.IsBusiness ? form.BusinessName[1] : null),
        ("Recipient First Name", form => form.PersonName.First),
        ("Recipient Middle Name", form => form.PersonName.Middle),
        ("Recipient Last Name (Surname)", form => form.PersonName.Last),
        ("Recipient Suffix", _ => null),
        ("Recipient Country", _ => "US"),
        ("Recipient Address Line 1", form => form.Address.Line1),
        ("Recipient Address Line 2", form => form.Address.Line2),
        ("Recipient City/Town", form => form.Address.City),
        ("Recipient State/Province/Territory", form => form.Address.State),
        ("Recipient ZIP/Postal Code", form => form.Address.Zip),
        ("Office Code", _ => null),
        ("Form Account Number", _ => null),
        ("2nd TIN Notice", _ => "N"),
        ("Box 1 - Nonemployee Compensation", form => Money(form.Contractor.Compensation)),
        ("Box 2 - Payer made direct sales totaling $5,000 or more of consumer products to a recipient for resale", _ => "N"),
        ("Box 3 - Excess golden parachute payments", _ => null),
        ("Box 4 - Federal income tax withheld", form => Money(form.Contractor.Withheld)),
        ("Combined Federal/State Filing (CF/SF)", _ => null),
        ("State 1", _ => null),
        ("State 1 - State Tax Withheld", _ => null),
        ("State 1 - State/Payer state number", _ => null),
        ("State 1 - State income", _ => null),
        ("State 1 - Local income tax withheld", _ => null),
        ("State 1 - Special Data Entries", _ => null),
        ("State 2", _ => null),
        ("State 2 - State Tax Withheld", _ => null),
        ("State 2 - State/Payer state number", _ => null),
        ("State 2 - State income", _ => null),
        ("State 2 - Local income tax withheld", _ => null),
        ("State 2 - Special Data Entries", _ => null),
    ];

    private static readonly Dictionary<int, (string Name, Func<Form, string> Value)[]> _years = new() { [2025] = _columns2025 };

    /// <summary>Gets the tax years the file can be written for.</summary>
    public static IReadOnlyList<int> Years { get; } = [.. _years.Keys.Order()];

    /// <summary>
    /// Finds why the file can't be written.
    /// </summary>
    /// <param name="year">The tax year.</param>
    /// <param name="contractors">The contractors.</param>
    /// <returns>The problems, one each, or none.</returns>
    public static IReadOnlyList<string> Validate(int year, IReadOnlyList<IrisContractor> contractors)
    {
        ArgumentNullException.ThrowIfNull(contractors);

        var problems = new List<string>();

        if (!_years.ContainsKey(year))
        {
            problems.Add($"This site has the layout of the file for tax year {string.Join(", ", Years)} only, not for {year}: the Internal Revenue Service publishes a new one for each year. Type the forms on the IRIS Taxpayer Portal, or update the site once the layout of {year} is added.");
        }

        if (contractors.Count > MaximumForms)
        {
            problems.Add($"A file holds at most {MaximumForms} forms, and there are {contractors.Count}: filter the records by employer or by name and make several files.");
        }

        foreach (var contractor in contractors)
        {
            Read(contractor, problems);
        }

        return problems;
    }

    /// <summary>
    /// Writes the file.
    /// </summary>
    /// <param name="year">The tax year.</param>
    /// <param name="contractors">The contractors, all of that year.</param>
    /// <returns>The header and a line for each contractor.</returns>
    /// <exception cref="InvalidOperationException">When <see cref="Validate"/> finds a problem.</exception>
    public static string Write(int year, IReadOnlyList<IrisContractor> contractors)
    {
        var problems = Validate(year, contractors);

        if (problems.Count > 0)
        {
            throw new InvalidOperationException("The IRIS file of Forms 1099-NEC can't be made: " + string.Join(" ", problems));
        }

        var columns = _years[year];
        var file = new StringBuilder();

        file.AppendJoin(',', columns.Select(column => Quote(column.Name))).Append("\r\n");

        foreach (var contractor in contractors)
        {
            var form = Read(contractor, []);

            file.AppendJoin(',', columns.Select(column => Quote(column.Value(form)))).Append("\r\n");
        }

        return file.ToString();
    }

    private static Form Read(IrisContractor contractor, List<string> problems)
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

        if (!isBusiness && (person.First is null || person.Last is null || new[] { person.First, person.Middle, person.Last }.Any(part => part?.Length > PersonNameLength)))
        {
            Problem($"{who} needs a first and a last name of at most {PersonNameLength} characters each.");
        }

        var phone = Digits(contractor.PayerPhone);

        return new Form(
            contractor,
            isBusiness,
            ein.Length == 9 ? $"{ein[..2]}-{ein[2..]}" : null,
            Lines(Clean(payer, "-#()&'"), NameLength, $"The name of {payer}", Problem),
            phone.Length == 11 && phone[0] == '1' ? phone[1..] : phone.Length == 10 ? phone : null,
            Address(contractor.PayerAddress, payer, Problem),
            isBusiness ? Lines(Clean(contractor.Name, "-#()&'"), NameLength, $"The name of {who}", Problem) : [null, null],
            person,
            Address(contractor.Address, who, Problem));
    }

    private static IrisAddress Address(IrisAddress address, string who, Action<string> problem)
    {
        address ??= new IrisAddress(null, null, null, null, null, null);

        if (!string.IsNullOrWhiteSpace(address.Country) && !string.Equals(address.Country.Trim(), "US", StringComparison.OrdinalIgnoreCase))
        {
            problem($"{who} has an address outside the United States: type the form on the IRIS Taxpayer Portal.");
        }

        var line1 = Clean(address.Line1, "-/");
        var line2 = Clean(address.Line2, "-/");
        var lines = line2.Length == 0 ? Lines(line1, AddressLength, $"The address of {who}", problem) : [line1, line2];
        var city = Clean((address.City ?? string.Empty).Replace('-', ' '), string.Empty, digits: false);
        var state = (address.State ?? string.Empty).Trim().ToUpperInvariant();
        var zip = Digits(address.Zip);

        if (line1.Length == 0 || city.Length == 0 || state.Length != 2 || !state.All(char.IsAsciiLetter) || zip.Length is not (5 or 9 or 12))
        {
            problem($"{who} needs a street address, a city, a two-letter state and a ZIP code.");
        }

        if (lines.Any(line => line?.Length > AddressLength) || city.Length > CityLength)
        {
            problem($"The address of {who} is too long: at most {AddressLength} characters a line and {CityLength} for the city.");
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

    private static (string First, string Middle, string Last) PersonName(string name)
    {
        var words = Clean(name, "-", digits: false).Split(' ', StringSplitOptions.RemoveEmptyEntries);

        return words.Length switch
        {
            0 => default,
            1 => (null, null, words[0]),
            _ => (words[0], words.Length > 2 ? string.Join(' ', words[1..^1]) : null, words[^1]),
        };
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
        => value is null ? string.Empty : value.Contains(',', StringComparison.Ordinal) || value.Contains('"', StringComparison.Ordinal) ? $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : value;

    private sealed record Form(
        IrisContractor Contractor,
        bool IsBusiness,
        string PayerTin,
        string[] PayerName,
        string PayerPhone,
        IrisAddress PayerAddress,
        string[] BusinessName,
        (string First, string Middle, string Last) PersonName,
        IrisAddress Address);
}

/// <summary>An address of the IRIS file.</summary>
/// <param name="Line1">The first line.</param>
/// <param name="Line2">The second line, or <see langword="null"/>.</param>
/// <param name="City">The city.</param>
/// <param name="State">The two-letter state.</param>
/// <param name="Zip">The ZIP code.</param>
/// <param name="Country">The country, or <see langword="null"/> for the United States.</param>
public sealed record IrisAddress(string Line1, string Line2, string City, string State, string Zip, string Country);

/// <summary>A contractor's Form 1099-NEC of the IRIS file.</summary>
/// <param name="Year">The tax year.</param>
/// <param name="PayerName">The payer's legal name.</param>
/// <param name="PayerEin">The payer's employer identification number.</param>
/// <param name="PayerPhone">The payer's phone, or <see langword="null"/>.</param>
/// <param name="PayerAddress">The payer's address.</param>
/// <param name="StaffMemberId">The contractor's staff member, to name them in a problem.</param>
/// <param name="Name">The contractor's name.</param>
/// <param name="TaxId">The contractor's tax id, with its dashes.</param>
/// <param name="Address">The contractor's address.</param>
/// <param name="Compensation">The nonemployee compensation.</param>
/// <param name="Withheld">The federal income tax withheld.</param>
/// <param name="Corrects">Whether the form corrects one already filed.</param>
public sealed record IrisContractor(
    int Year,
    string PayerName,
    string PayerEin,
    string PayerPhone,
    IrisAddress PayerAddress,
    string StaffMemberId,
    string Name,
    string TaxId,
    IrisAddress Address,
    decimal Compensation,
    decimal Withheld,
    bool Corrects);
