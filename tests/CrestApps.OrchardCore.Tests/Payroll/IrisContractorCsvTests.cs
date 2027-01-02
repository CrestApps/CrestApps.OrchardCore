using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.DataSources;
using Microsoft.AspNetCore.DataProtection;
using OrchardCore.DataSources;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// The CSV file of Forms 1099-NEC for the IRIS Taxpayer Portal, against the "1099-NEC Template Formatting Guidelines
/// TY2025" of the Internal Revenue Service (January 14, 2026).
/// </summary>
public sealed class IrisContractorCsvTests
{
    private static readonly IrisAddress _payer = new("1234 Midway Rd.", "Suite #5", "St. Louis", "mo", "12309-1234", "US");
    private static readonly IrisAddress _home = new("99 Rúa/Main St", null, "Winston-Salem", "NC", "27101", null);

    [Fact]
    public void AFile_HasTheGuidelinesColumns_AndOnlyTheCharactersTheyAllow()
    {
        var lines = IrisContractorCsv.Write(ShippedPayrollRules.ContractorForms(2025), 2025, [Contractor(), Contractor(name: "O'Brien Tile & Stone, LLC", taxId: "98-7654321", withheld: 240.5m)]).Split("\r\n");
        var header = Split(lines[0]);
        var person = Row(header, lines[1]);
        var business = Row(header, lines[2]);

        // Columns A to BB.
        Assert.Equal(54, header.Count);
        Assert.Equal(("Form Type", "Recipient TIN Type", "Box 1 - Nonemployee Compensation", "State 2 - Special Data Entries"), (header[0], header[19], header[37], header[53]));
        Assert.Equal(string.Empty, lines[3]);

        Assert.Equal(("1099-NEC", "2025", "EIN", "12-3456789", "B"), (person["Form Type"], person["Tax Year"], person["Payer TIN Type"], person["Payer Taxpayer ID Number"], person["Payer Name Type"]));

        // No period, no pound sign in an address, no hyphen in a city, a ZIP code of digits only.
        Assert.Equal(("Contoso Inc", "1234 Midway Rd", "Suite 5", "St Louis", "MO", "123091234"), (person["Payer Business or Entity Name Line 1"], person["Payer Address Line 1"], person["Payer Address Line 2"], person["Payer City/Town"], person["Payer State/Province/Territory"], person["Payer ZIP/Postal Code"]));
        Assert.Equal(("D", "2145555555"), (person["Payer Phone Type"], person["Payer Phone"]));
        Assert.Equal(("SSN", "123-45-6789", "I", "Lee", "Ann", "Park"), (person["Recipient TIN Type"], person["Recipient Taxpayer ID Number"], person["Recipient Name Type"], person["Recipient First Name"], person["Recipient Middle Name"], person["Recipient Last Name (Surname)"]));
        Assert.Equal(("99 Rua/Main St", "Winston Salem"), (person["Recipient Address Line 1"], person["Recipient City/Town"]));

        // An amount of nothing is an empty cell; a check box is Y or N.
        Assert.Equal(("3000.00", string.Empty, "N", "N"), (person["Box 1 - Nonemployee Compensation"], person["Box 4 - Federal income tax withheld"], person["2nd TIN Notice"], person["Box 2 - Payer made direct sales totaling $5,000 or more of consumer products to a recipient for resale"]));

        Assert.Equal(("EIN", "B", "O'Brien Tile & Stone LLC", string.Empty, "240.50"), (business["Recipient TIN Type"], business["Recipient Name Type"], business["Recipient Business or Entity Name Line 1"], business["Recipient First Name"], business["Box 4 - Federal income tax withheld"]));
    }

    [Fact]
    public void ASuffix_HasItsOwnColumn()
    {
        var lines = IrisContractorCsv.Write(ShippedPayrollRules.ContractorForms(2025), 2025, [Contractor(name: "Lee Ann Park, Jr.")]).Split("\r\n");
        var row = Row(Split(lines[0]), lines[1]);

        Assert.Equal(("Park", "Jr"), (row["Recipient Last Name (Surname)"], row["Recipient Suffix"]));
    }

    [Fact]
    public void ALongName_TakesTheSecondLine_AndIsNeverCut()
    {
        var lines = IrisContractorCsv.Write(ShippedPayrollRules.ContractorForms(2025), 2025, [Contractor(name: "The Very Long Named Tile and Stone Company of the North", taxId: "98-7654321")]).Split("\r\n");
        var row = Row(Split(lines[0]), lines[1]);

        Assert.Equal(("The Very Long Named Tile and Stone", "Company of the North"), (row["Recipient Business or Entity Name Line 1"], row["Recipient Business or Entity Name Line 2"]));
        Assert.Contains("too long", Refusal(2025, Contractor(name: string.Join(' ', Enumerable.Repeat("Stone", 20)), taxId: "98-7654321")), StringComparison.Ordinal);
    }

    [Fact]
    public void WhatTheFileCantHold_IsRefused_AndSaysWhy()
    {
        // Form 1099-NEC has other boxes from 2026, and no record has their layout.
        Assert.Contains("no layout of the file for tax year 2026", Refusal(2026, Contractor()), StringComparison.Ordinal);

        Assert.Contains("with its dashes", Refusal(2025, Contractor(taxId: "123456789")), StringComparison.Ordinal);
        Assert.Contains("View tax ids", Refusal(2025, Contractor(taxId: null)), StringComparison.Ordinal);
        Assert.Contains("begins with 9", Refusal(2025, Contractor(taxId: "912-70-1234")), StringComparison.Ordinal);
        Assert.Contains("outside the United States", Refusal(2025, Contractor() with { Address = _home with { Country = "CA" } }), StringComparison.Ordinal);
        Assert.Contains("a ZIP code", Refusal(2025, Contractor() with { Address = null }), StringComparison.Ordinal);
        Assert.Contains("corrects one already filed", Refusal(2025, Contractor() with { Corrects = true }), StringComparison.Ordinal);
        Assert.Contains("a first and a last name", Refusal(2025, Contractor(name: "Cher")), StringComparison.Ordinal);
        Assert.Contains("employer identification number", Refusal(2025, Contractor() with { PayerEin = null }), StringComparison.Ordinal);
        Assert.Contains("nothing in box 1", Refusal(2025, Contractor() with { Compensation = 0 }), StringComparison.Ordinal);
        Assert.Contains("at most 250 forms", Refusal(2025, [.. Enumerable.Repeat(Contractor(), 251)]), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheFormat_WritesTheLatestYear_FromTheDataSetsFields()
    {
        var protection = new EphemeralDataProtectionProvider();
        var format = new IrisContractorDataFileFormat(protection);

        Dictionary<string, object> Record(int year, string name)
            => new(StringComparer.Ordinal)
            {
                ["Year"] = year,
                ["Corrects"] = false,
                ["PayerEin"] = "12-3456789",
                ["PayerName"] = "Contoso",
                ["PayerAddress"] = "1 Main St",
                ["PayerCity"] = "Dallas",
                ["PayerState"] = "TX",
                ["PayerZip"] = "75001",
                ["StaffMemberId"] = "lee",
                ["Name"] = name,
                [ContractorRecordsDataSet.ProtectedTaxIdField] = FileTaxIds.Protect(protection, "123-45-6789"),
                ["Address"] = "2 Main St",
                ["City"] = "Dallas",
                ["State"] = "TX",
                ["Zip"] = "75001",
                ["Box1a"] = 700m,
                ["Box4"] = 0m,
            };

        async Task<string> WriteAsync(params Dictionary<string, object>[] rows)
        {
            var fields = rows[0].Keys.Select(name => new DataField(name, name, DataFieldType.Text)).ToList();

            async IAsyncEnumerable<DataBatch> Batches()
            {
                await Task.Yield();

                yield return new DataBatch(fields, [.. rows.Select(row => row.Values.ToArray())]);
            }

            await using var stream = new MemoryStream();

            await ShippedPayrollRules.WithFileLayoutsAsync(() => format.WriteAsync(stream, fields, Batches(), null, TestContext.Current.CancellationToken));

            return System.Text.Encoding.UTF8.GetString(stream.ToArray());
        }

        var file = await WriteAsync(Record(2024, "Old Year"), Record(2025, "Lee Park"));

        Assert.DoesNotContain("Old", file, StringComparison.Ordinal);
        Assert.Contains("SSN,123-45-6789,I,,,Lee,,Park,", file, StringComparison.Ordinal);

        // A number the data set didn't encrypt is no number.
        var typed = Record(2025, "Lee Park");

        typed[ContractorRecordsDataSet.ProtectedTaxIdField] = "123-45-6789";
        await Assert.ThrowsAsync<InvalidOperationException>(() => WriteAsync(typed));
    }

    private static string Refusal(int year, params IrisContractor[] contractors)
        => Assert.Throws<InvalidOperationException>(() => IrisContractorCsv.Write(ShippedPayrollRules.ContractorForms(year), year, contractors)).Message;

    private static IrisContractor Contractor(string name = "Lee Ann Park", string taxId = "123-45-6789", decimal withheld = 0)
        => new(2025, "Contoso, Inc.", "123456789", "+1 (214) 555-5555", _payer, "lee", name, taxId, _home, 3000, withheld, Corrects: false);

    private static Dictionary<string, string> Row(List<string> header, string line)
        => header.Zip(Split(line)).ToDictionary(pair => pair.First, pair => pair.Second, StringComparer.Ordinal);

    // Only a quoted cell holds a comma.
    private static List<string> Split(string line)
    {
        var cells = new List<string> { string.Empty };
        var quoted = false;

        foreach (var character in line)
        {
            if (character == '"')
            {
                quoted = !quoted;
            }
            else if (character == ',' && !quoted)
            {
                cells.Add(string.Empty);
            }
            else
            {
                cells[^1] += character;
            }
        }

        return cells;
    }
}
