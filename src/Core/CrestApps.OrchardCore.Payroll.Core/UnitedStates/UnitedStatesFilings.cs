using System.Globalization;
using System.Text;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// The tax codes of the federal rules the United States recipes ship.
/// </summary>
public static class UnitedStatesTaxCodes
{
    /// <summary>Federal income tax.</summary>
    public const string IncomeTax = "US-FIT";

    /// <summary>Social Security, employee.</summary>
    public const string SocialSecurity = "US-SS-EE";

    /// <summary>Social Security, employer.</summary>
    public const string SocialSecurityEmployer = "US-SS-ER";

    /// <summary>Medicare, employee.</summary>
    public const string Medicare = "US-MED-EE";

    /// <summary>Medicare, employer.</summary>
    public const string MedicareEmployer = "US-MED-ER";

    /// <summary>Additional Medicare, employee.</summary>
    public const string AdditionalMedicare = "US-MED-ADD";

    /// <summary>Federal unemployment.</summary>
    public const string Unemployment = "US-FUTA";
}

/// <summary>
/// The stored names of the United States tax forms the United States recipe adds, which the EFW2 file and the data sets
/// read.
/// </summary>
public static class UnitedStatesTaxForms
{
    /// <summary>The federal jurisdiction, whose forms these are.</summary>
    public const string Jurisdiction = "US";

    /// <summary>Form 941, the employer's quarterly federal tax return.</summary>
    public const string Form941 = "US-941";

    /// <summary>Form 940, the employer's annual federal unemployment return.</summary>
    public const string Form940 = "US-940";

    /// <summary>Form 943, the employer's annual federal tax return for agricultural employees.</summary>
    public const string Form943 = "US-943";

    /// <summary>Form 944, the annual return of an employer told to file it in place of Form 941.</summary>
    public const string Form944 = "US-944";

    /// <summary>Form 945, the annual return of withheld federal income tax.</summary>
    public const string Form945 = "US-945";

    /// <summary>Forms W-2 and W-3, the wage and tax statements.</summary>
    public const string FormW2 = "US-W2";

    /// <summary>Forms 1099-NEC and 1096, nonemployee compensation.</summary>
    public const string Form1099Nec = "US-1099NEC";

    /// <summary>The prefix of the form box names pay codes report W-2 boxes to, such as W2:12D.</summary>
    public const string FormW2PayCodeFieldPrefix = "W2:";

    /// <summary>The tax code of backup withholding on contractors' payments.</summary>
    public const string BackupWithholdingCode = "US-BWH";
}

/// <summary>
/// Writes the Social Security Administration's EFW2 file of wage statements: a submitter record (RA), then for each
/// employer its record (RE), a record per person (RW) with a second one (RO) for who has an amount only that one holds,
/// their total records (RT and RU), and a final record (RF); every record 512 characters, amounts in cents right-aligned
/// with zeros, text upper-cased and left-aligned with spaces. The positions are those of the specification for tax year
/// 2026 (SSA Publication 42-007 of December 7, 2026, in tests/fixtures/tax/efw2-2026.json). What the file can't carry is
/// refused with <see cref="Unwritten"/> and never guessed.
/// </summary>
public static class UnitedStatesEfw2
{
    /// <summary>The length of every record.</summary>
    public const int RecordLength = 512;

    /// <summary>The box with the part of box 11 that is of a section 457(b) plan.</summary>
    public const string Section457Box = "11A";

    /// <summary>The box with the part of box 11 that is of any other nonqualified plan.</summary>
    public const string OtherNonqualifiedBox = "11B";

    /// <summary>The money fields of an RW record (box: start, length 11) and of the RT record (start, length 15).</summary>
    public static readonly IReadOnlyList<(string Box, int Employee, int Total)> MoneyFields =
    [
        ("1", 188, 10),
        ("2", 199, 25),
        ("3", 210, 40),
        ("4", 221, 55),
        ("5", 232, 70),
        ("6", 243, 85),
        ("7", 254, 100),
        ("10", 276, 130),
        (Section457Box, 353, 235),
        (OtherNonqualifiedBox, 375, 265),
        ("12D", 287, 145),
        ("12E", 298, 160),
        ("12F", 309, 175),
        ("12G", 320, 190),
        ("12H", 331, 205),
        ("12W", 364, 250),
        ("12Q", 386, 280),
        ("12C", 408, 310),
        ("12V", 419, 340),
        ("12Y", 430, 355),
        ("12AA", 441, 370),
        ("12BB", 452, 385),
        ("12DD", 463, 295),
        ("12FF", 474, 400),
    ];

    /// <summary>The money fields of an RO record (box: start, length 11) and of the RU record (start, length 15).</summary>
    public static readonly IReadOnlyList<(string Box, int Employee, int Total)> OptionalMoneyFields =
    [
        ("8", 12, 10),
        ("12R", 34, 40),
        ("12S", 45, 55),
        ("12T", 56, 70),
        ("12M", 67, 85),
        ("12N", 78, 100),
        ("12Z", 89, 115),
        ("12EE", 111, 145),
        ("12GG", 122, 160),
        ("12HH", 133, 175),
        ("12II", 144, 190),
        ("12A", 155, 205),
        ("12B", 166, 220),
        ("12J", 177, 235),
        ("12K", 188, 250),
        ("12L", 199, 265),
        ("12P", 210, 280),
        ("12TA", 221, 295),
        ("12TP", 232, 310),
        ("12TT", 243, 325),
    ];

    /// <summary>The box with the occupation codes of a person's cash tips (code TP).</summary>
    public const string TippedOccupationBox = "14b";

    // The amounts nothing is written for, which the specification fills with zeros: the tax a payer
    // of sick pay withheld, codes A and B together (until tax year 2025), and those of Puerto Rico and the
    // other territories.
    private static readonly int[] _totalZeros = [325];
    private static readonly int[] _optionalZeros = [23, 275, 286, 297, 308, 319, 330, 341, 363, 374];
    private static readonly int[] _optionalTotalZeros = [25, 355, 370, 385, 400, 415, 430, 445, 460, 475];

    /// <summary>
    /// The box 12 codes of retirement plan contributions, any of which sets the retirement plan indicator (box 13). Those of a
    /// section 457(b) plan, G and EE, don't: the instructions of Form W-2 say not to check the box for one.
    /// </summary>
    public static readonly IReadOnlyList<string> RetirementPlanCodes = ["12D", "12E", "12F", "12H", "12S", "12AA", "12BB"];

    /// <summary>
    /// Gets the boxes of a person with an amount the file can't hold: what is in box 11 without its kind of plan (the
    /// file has a field for each), a box 12 code the specification has no field for, cash tips (code TP) without one or two occupation codes in
    /// box 14b, and an amount below zero, which the file has no sign for. A file with one of them is refused, rather
    /// than written without it.
    /// </summary>
    /// <param name="boxes">The person's boxes.</param>
    /// <param name="codes">The person's boxes that hold a text, or <see langword="null"/>.</param>
    /// <returns>The boxes and their amounts, such as 12W 1200.00, or an empty text.</returns>
    public static string Unwritten(IReadOnlyDictionary<string, decimal> boxes, IReadOnlyDictionary<string, string> codes = null)
    {
        ArgumentNullException.ThrowIfNull(boxes);

        var unwritten = boxes
            .Where(pair => MoneyFields.Concat(OptionalMoneyFields).Any(field => field.Box == pair.Key)
                ? pair.Value < 0
                : pair.Key == "11"
                    ? pair.Value != boxes.GetValueOrDefault(Section457Box) + boxes.GetValueOrDefault(OtherNonqualifiedBox)
                    : pair.Value != 0 && pair.Key.StartsWith("12", StringComparison.Ordinal) && pair.Key.Length > 2)
            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => $"{pair.Key} {pair.Value.ToString("0.00", CultureInfo.InvariantCulture)}")
            .ToList();
        var occupations = codes?.GetValueOrDefault(TippedOccupationBox);

        if (boxes.GetValueOrDefault("12TP") > 0 && !(OccupationCodes(occupations) is { Count: 1 or 2 } tipped && tipped.All(code => code.Length == 3 && code.All(char.IsAsciiDigit))))
        {
            unwritten.Add($"{TippedOccupationBox} {(string.IsNullOrWhiteSpace(occupations) ? "without an occupation code" : occupations)}");
        }

        return string.Join(", ", unwritten);
    }

    // The codes of box 14b, which the form writes as 102, 101.
    private static List<string> OccupationCodes(string codes)
        => [.. (codes ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    /// <summary>
    /// Writes the file.
    /// </summary>
    /// <param name="submitter">The submitter (the first employer).</param>
    /// <param name="employers">The employers, each with its people.</param>
    /// <param name="year">The tax year.</param>
    /// <returns>The file's text, records ending with a carriage return and a line feed.</returns>
    public static string Write(Efw2Submitter submitter, IReadOnlyList<Efw2Employer> employers, int year)
    {
        ArgumentNullException.ThrowIfNull(submitter);
        ArgumentNullException.ThrowIfNull(employers);

        var file = new StringBuilder();
        var people = 0;

        file.Append(Submitter(submitter)).Append("\r\n");

        foreach (var employer in employers)
        {
            file.Append(Employer(employer, year)).Append("\r\n");

            foreach (var person in employer.People)
            {
                file.Append(Employee(person)).Append("\r\n");

                if (HasOptional(person))
                {
                    file.Append(EmployeeOptional(person)).Append("\r\n");
                }
            }

            file.Append(Total(employer.People)).Append("\r\n");

            if (employer.People.Any(HasOptional))
            {
                file.Append(TotalOptional(employer.People)).Append("\r\n");
            }

            people += employer.People.Count;
        }

        var final = Blank("RF");

        Set(final, 8, 9, people.ToString(CultureInfo.InvariantCulture), numeric: true);
        file.Append(final).Append("\r\n");

        return file.ToString();
    }

    internal static string Submitter(Efw2Submitter submitter)
    {
        var record = Blank("RA");

        Set(record, 3, 9, Digits(submitter.Ein), numeric: true);
        Set(record, 12, 8, submitter.UserId);
        Set(record, 29, 1, "0");
        Set(record, 36, 2, "98");
        Set(record, 38, 57, submitter.Name);
        Set(record, 95, 22, submitter.Address.Location);
        Set(record, 117, 22, submitter.Address.Delivery);
        Set(record, 139, 22, submitter.Address.City);
        Set(record, 161, 2, submitter.Address.State);
        Set(record, 163, 5, submitter.Address.Zip);
        Set(record, 168, 4, submitter.Address.ZipExtension);
        Set(record, 217, 57, submitter.Name);
        Set(record, 274, 22, submitter.Address.Location);
        Set(record, 296, 22, submitter.Address.Delivery);
        Set(record, 318, 22, submitter.Address.City);
        Set(record, 340, 2, submitter.Address.State);
        Set(record, 342, 5, submitter.Address.Zip);
        Set(record, 347, 4, submitter.Address.ZipExtension);
        Set(record, 396, 27, submitter.ContactName);
        Set(record, 423, 15, Digits(submitter.ContactPhone));
        Set(record, 446, 40, submitter.ContactEmail, upper: false);

        // The preparer code: the employer prepared its own file.
        Set(record, 500, 1, "L");

        return new string(record);
    }

    internal static string Employer(Efw2Employer employer, int year)
    {
        var record = Blank("RE");

        Set(record, 3, 4, year.ToString(CultureInfo.InvariantCulture), numeric: true);
        Set(record, 8, 9, Digits(employer.Ein), numeric: true);
        Set(record, 26, 1, "0");
        Set(record, 40, 57, employer.Name);
        Set(record, 97, 22, employer.Address.Location);
        Set(record, 119, 22, employer.Address.Delivery);
        Set(record, 141, 22, employer.Address.City);
        Set(record, 163, 2, employer.Address.State);
        Set(record, 165, 5, employer.Address.Zip);
        Set(record, 170, 4, employer.Address.ZipExtension);
        Set(record, 174, 1, "N");
        Set(record, 219, 1, employer.EmploymentCode);
        Set(record, 221, 1, "0");
        Set(record, 222, 27, employer.ContactName);
        Set(record, 249, 15, Digits(employer.ContactPhone));
        Set(record, 279, 40, employer.ContactEmail, upper: false);
        Set(record, 319, 10, employer.SignaturePin);

        return new string(record);
    }

    /// <summary>
    /// Gets whether a text is an employer signature PIN, as the specification writes it (section 4.2.6): S-123456-6, whose
    /// last digit is the Luhn check digit of the six.
    /// </summary>
    /// <param name="pin">The text.</param>
    /// <returns><see langword="true"/> when it is one.</returns>
    public static bool IsSignaturePin(string pin)
    {
        if (pin is not ['S', '-', _, _, _, _, _, _, '-', _] || !pin[2..8].All(char.IsAsciiDigit) || !char.IsAsciiDigit(pin[9]))
        {
            return false;
        }

        var sum = pin[2..8].Select((digit, index) => (digit - '0') * (index % 2 == 1 ? 2 : 1)).Sum(value => value > 9 ? value - 9 : value);

        return (sum + pin[9] - '0') % 10 == 0;
    }

    internal static string Employee(Efw2Person person)
    {
        var record = Blank("RW");

        Set(record, 3, 9, Digits(person.Ssn), numeric: true);
        Set(record, 12, 15, person.FirstName);
        Set(record, 27, 15, person.MiddleName);
        Set(record, 42, 20, person.LastName);
        Set(record, 62, 4, person.Suffix);
        Set(record, 66, 22, person.Address.Location);
        Set(record, 88, 22, person.Address.Delivery);
        Set(record, 110, 22, person.Address.City);
        Set(record, 132, 2, person.Address.State);
        Set(record, 134, 5, person.Address.Zip);
        Set(record, 139, 4, person.Address.ZipExtension);

        foreach (var (box, start, _) in MoneyFields)
        {
            Set(record, start, 11, Cents(person.Boxes.GetValueOrDefault(box)), numeric: true);
        }

        // Box 13: a statutory employee, a retirement plan, and sick pay another payer paid.
        Set(record, 486, 1, "0");
        Set(record, 488, 1, RetirementPlanCodes.Any(code => person.Boxes.GetValueOrDefault(code) > 0) ? "1" : "0");
        Set(record, 489, 1, "0");

        if (person.Boxes.GetValueOrDefault("12TP") > 0)
        {
            var codes = OccupationCodes(person.OccupationCodes);

            Set(record, 490, 3, codes.ElementAtOrDefault(0));
            Set(record, 493, 3, codes.ElementAtOrDefault(1));
        }

        return new string(record);
    }

    private static bool HasOptional(Efw2Person person)
        => OptionalMoneyFields.Any(field => person.Boxes.GetValueOrDefault(field.Box) > 0);

    private static string EmployeeOptional(Efw2Person person)
    {
        var record = Blank("RO");

        foreach (var (box, start, _) in OptionalMoneyFields)
        {
            Set(record, start, 11, Cents(person.Boxes.GetValueOrDefault(box)), numeric: true);
        }

        Zeros(record, _optionalZeros, 11);

        return new string(record);
    }

    internal static string Total(IReadOnlyList<Efw2Person> people)
    {
        var record = Blank("RT");

        Set(record, 3, 7, people.Count.ToString(CultureInfo.InvariantCulture), numeric: true);

        foreach (var (box, _, start) in MoneyFields)
        {
            Set(record, start, 15, Cents(people.Sum(person => person.Boxes.GetValueOrDefault(box))), numeric: true);
        }

        Zeros(record, _totalZeros, 15);

        return new string(record);
    }

    private static string TotalOptional(IReadOnlyList<Efw2Person> people)
    {
        var record = Blank("RU");

        // How many RO records, not how many people.
        Set(record, 3, 7, people.Count(HasOptional).ToString(CultureInfo.InvariantCulture), numeric: true);

        foreach (var (box, _, start) in OptionalMoneyFields)
        {
            Set(record, start, 15, Cents(people.Sum(person => person.Boxes.GetValueOrDefault(box))), numeric: true);
        }

        Zeros(record, _optionalTotalZeros, 15);

        return new string(record);
    }

    private static void Zeros(char[] record, int[] starts, int length)
    {
        foreach (var start in starts)
        {
            Set(record, start, length, null, numeric: true);
        }
    }

    internal static char[] Blank(string identifier)
    {
        var record = new char[RecordLength];

        Array.Fill(record, ' ');
        record[0] = identifier[0];
        record[1] = identifier[1];

        return record;
    }

    // Puts a value at a 1-based position: text left-aligned and cut, numbers right-aligned with zeros.
    internal static void Set(char[] record, int start, int length, string value, bool numeric = false, bool upper = true)
    {
        var text = value ?? string.Empty;

        text = numeric ? text.PadLeft(length, '0')[^length..] : (upper ? Clean(text).ToUpperInvariant() : text);

        for (var i = 0; i < length; i++)
        {
            record[start - 1 + i] = i < text.Length ? text[i] : (numeric ? '0' : ' ');
        }
    }

    private static string Cents(decimal amount)
        => ((long)Math.Round(Math.Max(0, amount) * 100, MidpointRounding.AwayFromZero)).ToString(CultureInfo.InvariantCulture);

    internal static string Digits(string value)
        => new([.. (value ?? string.Empty).Where(char.IsAsciiDigit)]);

    internal static string Clean(string value)
        => new([.. value.Normalize(NormalizationForm.FormD).Where(character => character is >= ' ' and <= '~')]);
}

/// <summary>An address as the EFW2 file wants it.</summary>
public sealed record Efw2Address(string Location, string Delivery, string City, string State, string Zip, string ZipExtension)
{
    /// <summary>An empty address.</summary>
    public static Efw2Address Empty { get; } = new(null, null, null, null, null, null);
}

/// <summary>The submitter of an EFW2 file.</summary>
public sealed record Efw2Submitter(string Ein, string UserId, string Name, Efw2Address Address, string ContactName, string ContactPhone, string ContactEmail);

/// <summary>
/// An employer of an EFW2 file. Its employment code says the return it files: R for Form 941, F for Form 944 and A for
/// Form 943. The signature PIN is the one the Social Security Administration gave the employer, if it asked for one.
/// </summary>
public sealed record Efw2Employer(string Ein, string Name, Efw2Address Address, IReadOnlyList<Efw2Person> People, string ContactName = null, string ContactPhone = null, string ContactEmail = null, string EmploymentCode = "R", string SignaturePin = null);

/// <summary>A person of an EFW2 file.</summary>
public sealed record Efw2Person(string Ssn, string FirstName, string MiddleName, string LastName, Efw2Address Address, IReadOnlyDictionary<string, decimal> Boxes, string Suffix = null, string OccupationCodes = null);
