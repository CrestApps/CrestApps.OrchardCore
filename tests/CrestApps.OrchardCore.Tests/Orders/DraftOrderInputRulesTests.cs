using System.Globalization;
using CrestApps.OrchardCore.Orders.Services;

namespace CrestApps.OrchardCore.Tests.Orders;

/// <summary>
/// The draft order editor's limits, which moved from <c>DraftOrdersAdminController</c> into
/// <see cref="DraftOrderInputRules"/>. These pin what the editor did before the move: at most 100 lines, at most 10,000
/// units of a line, a quoted price from zero to below a hundred million, and a pay-by date kept at noon UTC.
/// </summary>
public sealed class DraftOrderInputRulesTests
{
    /// <summary>
    /// The limits are the editor's: 100 lines and 10,000 units of a line.
    /// </summary>
    [Fact]
    public void Limits_AreTheEditors()
    {
        // Assert
        Assert.Equal(100, DraftOrderInputRules.MaxLines);
        Assert.Equal(10_000, DraftOrderInputRules.MaxQuantity);
    }

    /// <summary>
    /// A quoted price from zero to below a hundred million is kept; a negative one or a hundred million is not.
    /// </summary>
    [Theory]
    [InlineData("0", true)]
    [InlineData("19.99", true)]
    [InlineData("99999999.99", true)]
    [InlineData("100000000", false)]
    [InlineData("-0.01", false)]
    public void IsAcceptedPrice_AcceptsAPriceFromZeroToBelowAHundredMillion(string price, bool expected)
    {
        // Act
        var accepted = DraftOrderInputRules.IsAcceptedPrice(decimal.Parse(price, CultureInfo.InvariantCulture));

        // Assert
        Assert.Equal(expected, accepted);
    }

    /// <summary>
    /// The pay-by date is kept at noon UTC of the date picked, whatever time came with it.
    /// </summary>
    [Fact]
    public void ToDueUtc_KeepsTheDateAtNoonUtc()
    {
        // Act
        var due = DraftOrderInputRules.ToDueUtc(new DateTime(2026, 12, 15, 23, 45, 0, DateTimeKind.Local));

        // Assert
        Assert.Equal(new DateTime(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc), due);
        Assert.Equal(DateTimeKind.Utc, due.Kind);
    }
}
