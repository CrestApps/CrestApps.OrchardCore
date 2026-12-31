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
            UnitedStatesEfw2.MoneyFields.ToDictionary(field => field.Box, field => PayrollFilingRecords.Money(row, "Box" + field.Box), StringComparer.Ordinal),
            PayrollFilingRecords.Text(row, "Suffix")));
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
            throw new InvalidOperationException($"The {file} file holds only boxes 1 to 7 and 10 and codes D to H of box 12, so it can't carry these amounts: {string.Join("; ", unwritten.Select(row => PayrollFilingRecords.Text(row, "StaffMemberId") + ": " + PayrollFilingRecords.Text(row, WageRecordsDataSet.OtherBoxesField)))}. File these wage statements another way, such as on the agency's own site.");
        }
    }

    /// <summary>Gets a row's employer.</summary>
    /// <param name="row">The row.</param>
    /// <param name="people">Its people.</param>
    /// <returns>The employer.</returns>
    public static Efw2Employer Employer(Dictionary<string, object> row, IReadOnlyList<Efw2Person> people)
        => new(PayrollFilingRecords.Text(row, "EmployerEin") ?? string.Empty, PayrollFilingRecords.Text(row, "EmployerName"), Address(row, "Employer"), people);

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
