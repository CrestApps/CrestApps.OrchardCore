using System.Globalization;
using System.Text.Json;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Tests.Taxation;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// The EFW2 file against every field of the Social Security Administration's specification for tax year 2026
/// (Publication 42-007), which is in tests/fixtures/tax/efw2-2026.json with the page of each.
/// </summary>
public sealed class Efw2FileTests
{
    // The amounts without a code, by the record and position of their field.
    private static readonly Dictionary<string, string> _boxes = new(StringComparer.Ordinal)
    {
        ["RW188"] = "1", ["RW199"] = "2", ["RW210"] = "3", ["RW221"] = "4", ["RW232"] = "5", ["RW243"] = "6", ["RW254"] = "7", ["RW276"] = "10", ["RW353"] = "11A", ["RW375"] = "11B", ["RO12"] = "8",
        ["RT10"] = "1", ["RT25"] = "2", ["RT40"] = "3", ["RT55"] = "4", ["RT70"] = "5", ["RT85"] = "6", ["RT100"] = "7", ["RT130"] = "10", ["RT235"] = "11A", ["RT265"] = "11B", ["RU10"] = "8",
    };

    private static readonly Dictionary<string, List<Field>> _records = JsonSerializer.Deserialize<Specification>(
        File.ReadAllText(Path.Combine(ShippedTaxRules.Root(), "tests", "fixtures", "tax", "efw2-2026.json")),
        JsonSerializerOptions.Web).Records;

    [Fact]
    public void EveryField_IsWhereTheSpecificationHasIt()
    {
        // Arrange: a different amount in every box the specification has a field for, for two people.
        var boxes = _records["RW"].Concat(_records["RO"])
            .Select(field => Box(_records["RW"].Contains(field) ? "RW" : "RO", field))
            .Where(box => box is not null)
            .Select((box, index) => (box, Amount: 100.01m + (index * 3)))
            .ToDictionary(pair => pair.box, pair => pair.Amount, StringComparer.Ordinal);
        var people = new[] { Person(boxes, "102, 101"), Person(boxes.ToDictionary(pair => pair.Key, pair => pair.Value * 2, StringComparer.Ordinal), "000") };

        // Act
        var file = Write(people);

        // Assert
        Assert.Equal(["RA", "RE", "RW", "RO", "RW", "RO", "RT", "RU", "RF"], file.Select(record => record[..2]));
        Assert.Equal(string.Empty, UnitedStatesEfw2.Unwritten(boxes, new Dictionary<string, string> { ["14b"] = "102, 101" }));

        foreach (var (record, index) in file.Select((record, index) => (record, index)))
        {
            var identifier = record[..2];
            var factor = identifier is "RT" or "RU" ? 3 : index > 3 ? 2 : 1;

            Assert.Equal(512, record.Length);

            foreach (var field in _records[identifier])
            {
                var value = record.Substring(field.Start - 1, field.Length);

                if (field.Kind == "blank")
                {
                    Assert.True(string.IsNullOrWhiteSpace(value), $"{identifier} {field.Start} (page {field.Page}) is reserved and has '{value}'.");
                }
                else if (field.Kind == "money")
                {
                    var amount = Box(identifier, field) is { } box ? boxes[box] * factor : 0;

                    Assert.True(value == ((long)(amount * 100)).ToString(CultureInfo.InvariantCulture).PadLeft(field.Length, '0'), $"{identifier} {field.Start}, {field.Name} (page {field.Page}), has '{value}' for {amount}.");
                }
            }
        }

        // Box 13 and box 14b, then the people of each total.
        Assert.Equal("0 10102101", At(file[2], 486, 10));
        Assert.Equal("0 10000   ", At(file[4], 486, 10));
        Assert.Equal(("0000002", "0000002", "000000002"), (At(file[6], 3, 7), At(file[7], 3, 7), At(file[8], 8, 9)));

        // The employer's contact, which the agency requires.
        Assert.Equal("R", At(file[1], 219, 1));
        Assert.Equal(("PAT LEE", "5550100", "pat@contoso.test"), (At(file[1], 222, 27).TrimEnd(), At(file[1], 249, 15).TrimEnd(), At(file[1], 279, 40).TrimEnd()));
    }

    [Fact]
    public void TheSecondRecord_IsOnlyForWhoNeedsIt()
    {
        var plain = new Dictionary<string, decimal>(StringComparer.Ordinal) { ["1"] = 1000, ["12DD"] = 50 };
        var overtime = new Dictionary<string, decimal>(StringComparer.Ordinal) { ["1"] = 1000, ["12TT"] = 100 };

        Assert.Equal(["RA", "RE", "RW", "RT", "RF"], Write([Person(plain)]).Select(record => record[..2]));

        var file = Write([Person(plain), Person(overtime)]);

        Assert.Equal(["RA", "RE", "RW", "RW", "RO", "RT", "RU", "RF"], file.Select(record => record[..2]));
        Assert.Equal(("0000002", "0000001"), (At(file[5], 3, 7), At(file[6], 3, 7)));

        // No occupation codes without cash tips.
        Assert.Equal("      ", At(file[3], 490, 6));
    }

    [Theory]
    [InlineData("102, 101", "")]
    [InlineData("000", "")]
    [InlineData("102, 101, 103", "14b 102, 101, 103")]
    [InlineData("12", "14b 12")]
    [InlineData(null, "14b without an occupation code")]
    public void CashTips_NeedOneOrTwoOccupationCodes(string codes, string unwritten)
        => Assert.Equal(unwritten, UnitedStatesEfw2.Unwritten(new Dictionary<string, decimal> { ["12TP"] = 10 }, new Dictionary<string, string> { ["14b"] = codes }));

    // The examples of the specification, section 4.2.6.
    [Theory]
    [InlineData("S-123456-6", true)]
    [InlineData("s-123456-6", false)]
    [InlineData("S 123456 6", false)]
    [InlineData("S-XXXXXX-6", false)]
    [InlineData("S-123456-Y", false)]
    [InlineData("S-123456-4", false)]
    [InlineData("?", false)]
    public void ASignaturePin_FollowsTheSpecificationsExamples(string pin, bool valid)
        => Assert.Equal(valid, UnitedStatesEfw2.IsSignaturePin(pin));

    [Fact]
    public void TheEmployersRecord_HasItsSignaturePin_OrBlanks()
    {
        var employer = new Efw2Employer("12-3456789", "Contoso Holdings", Efw2Address.Empty, [], SignaturePin: "S-123456-6");

        Assert.Equal("S-123456-6", At(UnitedStatesEfw2.Employer(employer, 2026), 319, 10));
        Assert.Equal(new string(' ', 10), At(UnitedStatesEfw2.Employer(employer with { SignaturePin = null }, 2026), 319, 10));
    }

    [Theory]
    [InlineData(300, 200, 100, "")]
    [InlineData(300, 300, 0, "")]
    [InlineData(300, 200, 0, "11 300.00")]
    [InlineData(300, 0, 0, "11 300.00")]
    public void Box11_NeedsItsKindOfPlan(decimal total, decimal section457, decimal other, string unwritten)
        => Assert.Equal(unwritten, UnitedStatesEfw2.Unwritten(new Dictionary<string, decimal> { ["11"] = total, ["11A"] = section457, ["11B"] = other }));

    private static string Box(string record, Field field)
        => _boxes.GetValueOrDefault(record + field.Start.ToString(CultureInfo.InvariantCulture)) ?? (field.Code is null or "A+B" ? null : "12" + field.Code);

    private static string At(string record, int start, int length)
        => record.Substring(start - 1, length);

    private static Efw2Person Person(Dictionary<string, decimal> boxes, string codes = null)
        => new("123-45-6789", "Lee", null, "Park", Efw2Address.Empty, boxes, OccupationCodes: codes);

    private static string[] Write(IReadOnlyList<Efw2Person> people)
    {
        var address = new Efw2Address(null, "1 Main St", "Springfield", "IL", "62701", null);

        return UnitedStatesEfw2.Write(
            new Efw2Submitter("12-3456789", "ABCD1234", "Contoso Holdings", address, "Pat Lee", "555-0100", "pat@contoso.test"),
            [new Efw2Employer("12-3456789", "Contoso Holdings", address, people, "Pat Lee", "555-0100", "pat@contoso.test")],
            2026).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
    }

    private sealed record Specification(Dictionary<string, List<Field>> Records);

    private sealed record Field(int Start, int Length, string Kind, string Code, int Page, string Name);
}
