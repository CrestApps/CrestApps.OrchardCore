using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using Microsoft.AspNetCore.DataProtection;

namespace CrestApps.OrchardCore.Payroll.DataSources;

/// <summary>
/// Turns the rows of the W-2 wage records data sets into the employers and people of an EFW2 file, the federal one or a
/// state's.
/// </summary>
internal static class WageFilePeople
{
    /// <summary>
    /// Reads each row's person, with the full social security number.
    /// </summary>
    /// <param name="dataProtection">The data protection provider, to read the numbers.</param>
    /// <param name="rows">The rows.</param>
    /// <param name="file">The file's name, for a problem.</param>
    /// <returns>The person of each row.</returns>
    /// <exception cref="InvalidOperationException">When a row has no number.</exception>
    public static Dictionary<Dictionary<string, object>, Efw2Person> Read(IDataProtectionProvider dataProtection, List<Dictionary<string, object>> rows, string file)
    {
        var ssns = rows.ToDictionary(row => row, row => FileTaxIds.Unprotect(dataProtection, PayrollFilingRecords.Text(row, WageRecordsDataSet.ProtectedSsnField)));
        var missing = rows.Where(row => (ssns[row] ?? string.Empty).Count(char.IsAsciiDigit) != 9).ToList();

        if (missing.Count > 0)
        {
            throw new InvalidOperationException($"The {file} file needs each person's full social security number, and {missing.Count} rows have none (staff members {string.Join(", ", missing.Select(row => PayrollFilingRecords.Text(row, "StaffMemberId")).Distinct(StringComparer.Ordinal))}): the user who published the pipeline needs View tax ids for the employer, and each person needs a tax id on file.");
        }

        return rows.ToDictionary(row => row, row => new Efw2Person(
            ssns[row],
            PayrollFilingRecords.Text(row, "FirstName"),
            PayrollFilingRecords.Text(row, "MiddleName"),
            PayrollFilingRecords.Text(row, "LastName"),
            Address(row, string.Empty),
            UnitedStatesEfw2.MoneyFields.Concat(UnitedStatesEfw2.OptionalMoneyFields).ToDictionary(field => field.Box, field => PayrollFilingRecords.Money(row, "Box" + field.Box), StringComparer.Ordinal),
            PayrollFilingRecords.Text(row, "Suffix"),
            PayrollFilingRecords.Text(row, WageRecordsDataSet.TippedOccupationsField)));
    }

    /// <summary>
    /// Refuses amounts the federal records can't hold, rather than leaving them out.
    /// </summary>
    /// <param name="rows">The rows.</param>
    /// <param name="file">The file's name, for the problem.</param>
    /// <exception cref="InvalidOperationException">When a row has one.</exception>
    public static void CheckBoxes(IReadOnlyList<Dictionary<string, object>> rows, string file)
    {
        var unwritten = rows.Where(row => !string.IsNullOrEmpty(PayrollFilingRecords.Text(row, WageRecordsDataSet.OtherBoxesField))).ToList();

        if (unwritten.Count > 0)
        {
            throw new InvalidOperationException($"The {file} file can't carry these amounts: {string.Join("; ", unwritten.Select(row => PayrollFilingRecords.Text(row, "StaffMemberId") + ": " + PayrollFilingRecords.Text(row, WageRecordsDataSet.OtherBoxesField)))}. File these wage statements another way, such as on the agency's own site.");
        }
    }

    /// <summary>
    /// Refuses a file without the facts the Social Security Administration requires of the employer and the submitter.
    /// </summary>
    /// <param name="submitter">The submitter.</param>
    /// <param name="employers">The employers.</param>
    /// <exception cref="InvalidOperationException">When one is missing.</exception>
    public static void CheckEmployers(Efw2Submitter submitter, IReadOnlyList<Efw2Employer> employers)
    {
        var problems = new List<string>();

        if ((submitter.UserId ?? string.Empty).Trim().Length != 8)
        {
            problems.Add($"{submitter.Name} needs the eight-character user id of Business Services Online, as the account id of a tax registration whose agency is {WageRecordsDataSet.SsaAgency}.");
        }

        foreach (var employer in employers)
        {
            string[] missing =
            [
                .. UnitedStatesEfw2.Digits(employer.Ein).Length == 9 ? Array.Empty<string>() : ["a nine-digit employer identification number"],
                .. Missing(employer.Address.Delivery, "a street address"),
                .. Missing(employer.Address.City, "a city"),
                .. Missing(employer.Address.State, "a state"),
                .. Missing(employer.Address.Zip, "a ZIP code"),
                .. Missing(employer.ContactName, "a payroll contact's name"),
                .. Missing(employer.ContactPhone, "a payroll contact's phone number"),
                .. Missing(employer.ContactEmail, "a payroll contact's email address"),
                .. string.IsNullOrEmpty(employer.SignaturePin) || UnitedStatesEfw2.IsSignaturePin(employer.SignaturePin) ? Array.Empty<string>() : ["its employer signature PIN entered again on its 'United States' card"],
            ];

            if (missing.Length > 0)
            {
                problems.Add($"{employer.Name} needs {string.Join(", ", missing)}.");
            }
        }

        if (problems.Count > 0)
        {
            throw new InvalidOperationException($"The EFW2 file can't be made: {string.Join(" ", problems)}");
        }
    }

    private static string[] Missing(string value, string what)
        => string.IsNullOrWhiteSpace(value) ? [what] : [];

    /// <summary>Gets a row's employer.</summary>
    /// <param name="row">The row.</param>
    /// <param name="people">Its people.</param>
    /// <returns>The employer.</returns>
    public static Efw2Employer Employer(Dictionary<string, object> row, IReadOnlyList<Efw2Person> people)
        => new(PayrollFilingRecords.Text(row, "EmployerEin") ?? string.Empty, PayrollFilingRecords.Text(row, "EmployerName"), Address(row, "Employer"), people,
            PayrollFilingRecords.Text(row, "ContactName"),
            PayrollFilingRecords.Text(row, "ContactPhone"),
            PayrollFilingRecords.Text(row, "ContactEmail"),
            PayrollFilingRecords.Text(row, WageRecordsDataSet.EmploymentCodeField) is { Length: > 0 } code ? code : "R");

    /// <summary>Gets a row's employer as the submitter of the file.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The submitter.</returns>
    public static Efw2Submitter Submitter(Dictionary<string, object> row)
        => new(
            PayrollFilingRecords.Text(row, "EmployerEin"),
            PayrollFilingRecords.Text(row, "SubmitterUserId"),
            PayrollFilingRecords.Text(row, "EmployerName"),
            Address(row, "Employer"),
            PayrollFilingRecords.Text(row, "ContactName"),
            PayrollFilingRecords.Text(row, "ContactPhone"),
            PayrollFilingRecords.Text(row, "ContactEmail"));

    private static Efw2Address Address(Dictionary<string, object> row, string prefix)
        => new(null, PayrollFilingRecords.Text(row, prefix + "Address"), PayrollFilingRecords.Text(row, prefix + "City"), PayrollFilingRecords.Text(row, prefix + "State"), PayrollFilingRecords.Text(row, prefix + "Zip"), null);
}
