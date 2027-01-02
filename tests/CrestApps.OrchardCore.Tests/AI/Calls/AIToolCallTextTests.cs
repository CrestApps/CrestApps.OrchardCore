using System.Globalization;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Calls;

namespace CrestApps.OrchardCore.Tests.AI.Calls;

/// <summary>
/// The amounts on an approval card read as on the site's pages, and always say which currency they are in.
/// </summary>
public sealed class AIToolCallTextTests
{
    [Theory]
    [InlineData(1284, "USD", "$1,284.00 USD")]
    [InlineData(1284, "usd", "$1,284.00 USD")]
    [InlineData(1500, "KRW", "₩1,500 KRW")]
    [InlineData(1284, "ZZZ", "1,284.00 ZZZ")]
    [InlineData(1284, null, "1,284.00")]
    public void AnAmount_HasItsSymbolAndItsCode(int amount, string currency, string expected)
    {
        // Arrange
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");

        try
        {
            // Act and assert
            Assert.Equal(expected, AIToolCallText.Money(amount, currency));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void AListOfLongTexts_NamesEveryRecord_AndCutsEachOfThem()
    {
        // Arrange
        var replies = Enumerable.Range(1, 20).Select(number => $"T-{number:00} to Dana Reed: {new string('x', 400)}").ToArray();

        // Act
        var text = AIToolCallText.WithItems("Send public replies on 20 tickets.", replies);

        // Assert
        Assert.InRange(text.Length, 400, ToolApprovalRequests.MaxSummaryLength);
        Assert.All(Enumerable.Range(1, 20), number => Assert.Contains($" • T-{number:00} to Dana Reed", text, StringComparison.Ordinal));
        Assert.EndsWith("…", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(50)]
    public void AmountsAreNeverCut(int count)
    {
        // Arrange
        var invoices = Enumerable.Range(1, count).Select(number => ($"INV-{number:0000}, Northwind Traders of Georgetown, accounts.payable@northwind.example.com", "$1,284.00 USD"));

        // Act
        var text = AIToolCallText.WithItems($"E-mail {count} reminders.", invoices);

        // Assert
        var items = text.TrimEnd(' ', '…').Split(" • ")[1..];

        Assert.InRange(text.Length, 400, ToolApprovalRequests.MaxSummaryLength);
        Assert.InRange(items.Length, 9, 10);
        Assert.All(items, item => Assert.EndsWith("…, $1,284.00 USD", item, StringComparison.Ordinal));
    }

    [Fact]
    public void ACut_NeverLeavesHalfACharacter()
    {
        // Act
        var text = AIToolCallText.WithItems("Send public replies on 3 tickets.", Enumerable.Range(0, 3).Select(number => new string('x', number) + string.Concat(Enumerable.Repeat("😀", 200))));

        // Assert
        Assert.DoesNotContain(text.EnumerateRunes(), rune => rune == System.Text.Rune.ReplacementChar);
    }

    [Fact]
    public void AList_ShowsEveryRecordThatFits_AndNeverHalfOfOne()
    {
        // Arrange
        var records = Enumerable.Range(1, 40).Select(number => $"INV-{number:0000} Northwind Traders").ToArray();

        // Act
        var few = AIToolCallText.WithItems("E-mail 2 reminders.", records.Take(2));
        var many = AIToolCallText.WithItems("E-mail 40 reminders.", records);

        // Assert
        Assert.Equal("E-mail 2 reminders. • INV-0001 Northwind Traders • INV-0002 Northwind Traders", few);
        Assert.InRange(many.Length, 400, ToolApprovalRequests.MaxSummaryLength);
        Assert.EndsWith(" Northwind Traders …", many, StringComparison.Ordinal);
    }
}
