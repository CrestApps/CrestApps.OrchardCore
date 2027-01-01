using System.Text.Json;
using System.Text.RegularExpressions;
using CrestApps.Core;

namespace CrestApps.OrchardCore.ReferenceCompany.Tests;

/// <summary>
/// Checks on the source tables themselves, without a site.
/// </summary>
public sealed partial class ReferenceTablesTests
{
    private static readonly JsonSerializerOptions _indented = new() { WriteIndented = true };

    private readonly ReferenceTables _tables = ReferenceTables.Load();

    [Fact]
    public void CoreTables_HaveTheSizesThePlanGives()
    {
        Assert.Equal(24, _tables["staff"].Count);
        Assert.Equal(40, _tables["accounts"].Count);
        Assert.Equal(60, _tables["customers"].Count);
        Assert.Equal(8, _tables["staff"].Count(row => row["userName"] is not null));
        Assert.Equal(8, _tables.ReadJson("roles").AsArray().Count);
    }

    [Fact]
    public void Manifest_HasTheHashOfEveryFile()
    {
        var expected = _tables.ReadJson("manifest").AsObject().ToDictionary(pair => pair.Key, pair => pair.Value.GetValue<string>());
        var actual = _tables.ComputeHashes();

        Assert.True(
            expected.Count == actual.Count && actual.All(pair => expected.GetValueOrDefault(pair.Key) == pair.Value),
            "The pack changed. Check that the change is meant, then write this to manifest.json:" + Environment.NewLine + JsonSerializer.Serialize(actual, _indented));
    }

    [Fact]
    public void EveryTable_HasKeysOfItsOwn()
    {
        foreach (var name in _tables.Names)
        {
            Assert.Equal(_tables[name].Count, _tables[name].Select(row => row.Key).Distinct(StringComparer.Ordinal).Count());
        }
    }

    [Fact]
    public void EveryEmailAddress_IsReservedForExamples()
    {
        // The invoice of a recurring plan or an agreement is named after it and its day.
        var addresses = Cells().Where(cell => cell.Column != "invoice").SelectMany(cell => EmailAddress().Matches(cell.Value).Select(match => match.Value)).ToList();

        Assert.NotEmpty(addresses);
        Assert.All(addresses, address => Assert.Matches(@"@([a-z0-9-]+\.)*example\.com$", address));
    }

    [Fact]
    public void EveryPhoneNumber_IsInTheRangeKeptForFiction()
    {
        var phones = Cells().Where(cell => cell.Column.Contains("phone", StringComparison.OrdinalIgnoreCase) && cell.Value.Length > 0).Select(cell => cell.Value).ToList();

        Assert.NotEmpty(phones);
        Assert.All(phones, phone => Assert.Matches(@"^\+1[2-9]\d\d55501\d\d$", phone));
        Assert.Equal(phones.Count, phones.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void ReferenceId_IsStableAndValid()
    {
        var id = ReferenceId.For("invoice", "northwest-clinic-nov");

        Assert.StartsWith("45d", id, StringComparison.Ordinal);
        Assert.Equal(id, ReferenceId.For("invoice", "northwest-clinic-nov"));
        Assert.NotEqual(id, ReferenceId.For("order", "northwest-clinic-nov"));
        Assert.True(UniqueId.IsValid(id), id);
    }

    [Theory]
    [InlineData("key,text\na,\"one, two\"\n", "one, two")]
    [InlineData("key,text\r\na,\"say \"\"hi\"\"\"\r\n", "say \"hi\"")]
    [InlineData("key,text\na,\"two\nlines\"", "two\nlines")]
    public void CsvTable_ReadsQuotedValues(string text, string expected)
        => Assert.Equal(expected, Assert.Single(CsvTable.Parse("test", text))["text"]);

    [Theory]
    [InlineData("key,text\na,half \"open")]
    [InlineData("key,text\na,\"never closed\n")]
    [InlineData("key,text\na,\"closed\"early\n")]
    public void CsvTable_RefusesAQuoteOutOfPlace(string text)
        => Assert.Throws<InvalidOperationException>(() => CsvTable.Parse("test", text));

    [Fact]
    public void EveryTrap_NamesRowsThatExist()
    {
        foreach (var record in _tables["traps"].SelectMany(trap => trap["records"].Split(' ')))
        {
            var parts = record.Split(':');

            Assert.NotNull(_tables.Find(parts[0], parts[1]));
        }
    }

    [Fact]
    public void With_ChangesOneCellOfACopy()
    {
        var changed = _tables.With("accounts", "northwest-clinic", "name", "Changed");

        Assert.Equal("Changed", changed.Find("accounts", "northwest-clinic")["name"]);
        Assert.Throws<InvalidOperationException>(() => _tables.With("accounts", "northwest-clinic", "nmae", "Changed"));
        Assert.Equal("Northwest Clinic", _tables.Find("accounts", "northwest-clinic")["name"]);
    }

    private IEnumerable<(string Column, string Value)> Cells()
        => _tables.Names.SelectMany(name => _tables[name]).SelectMany(row => row.Values.Select(value => (value.Key, value.Value)));

    [GeneratedRegex(@"[^\s;,<>()""']+@[^\s;,<>()""']+\w")]
    private static partial Regex EmailAddress();
}
