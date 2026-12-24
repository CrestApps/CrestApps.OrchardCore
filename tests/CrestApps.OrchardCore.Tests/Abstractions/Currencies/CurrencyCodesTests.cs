using CrestApps.OrchardCore.Currencies;

namespace CrestApps.OrchardCore.Tests.Abstractions.Currencies;

public sealed class CurrencyCodesTests
{
    [Fact]
    public void All_ListsTheCommonCurrenciesOnce_InCodeOrder_WithTheirNames()
    {
        // Act
        var all = CurrencyCodes.All;

        // Assert
        Assert.Contains(all, currency => currency.Code == "USD" && !string.IsNullOrWhiteSpace(currency.EnglishName));
        Assert.Contains(all, currency => currency.Code == "EUR");
        Assert.Contains(all, currency => currency.Code == "JPY");
        Assert.Equal(all.Count, all.Select(currency => currency.Code).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(all.Select(currency => currency.Code).Order(StringComparer.Ordinal), all.Select(currency => currency.Code));
        Assert.All(all, currency => Assert.Matches("^[A-Z]{3}$", currency.Code));
    }

    [Theory]
    [InlineData("USD", true)]
    [InlineData(" cad ", true)]
    [InlineData("XYZ", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsKnown_MatchesTheCodeWhateverItsCase(string code, bool expected)
        => Assert.Equal(expected, CurrencyCodes.IsKnown(code));
}
