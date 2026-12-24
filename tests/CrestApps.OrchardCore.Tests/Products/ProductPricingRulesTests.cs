using CrestApps.OrchardCore.Products.Services;

namespace CrestApps.OrchardCore.Tests.Products;

/// <summary>
/// The product editor's price checks, which moved from <c>ProductPartDisplayDriver</c> into
/// <see cref="ProductPricingRules"/>. These pin what the editor did before the move: a price when one is needed, no
/// negative price, compare-at price or sale price, a sale price below the price and a sale that ends after it starts,
/// in the editor's order; and a currency code saved trimmed and in capitals.
/// </summary>
public sealed class ProductPricingRulesTests
{
    private static readonly DateTime _start = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Unspecified);

    /// <summary>
    /// Good prices and a sale that ends after it starts have no problem.
    /// </summary>
    [Fact]
    public void Check_WhenThePricesAreGood_ReturnsNoProblem()
    {
        // Act
        var problems = ProductPricingRules.Check(20m, priceRequired: true, 25m, 15m, _start, _start.AddDays(7));

        // Assert
        Assert.Empty(problems);
    }

    /// <summary>
    /// A product that needs a price and has none is refused; one that doesn't need a price may have none.
    /// </summary>
    [Fact]
    public void Check_WhenThePriceIsMissing_RefusesItOnlyWhenOneIsNeeded()
    {
        // Act
        var required = ProductPricingRules.Check(null, priceRequired: true, null, null, null, null);
        var optional = ProductPricingRules.Check(null, priceRequired: false, null, null, null, null);

        // Assert
        Assert.Equal([ProductPriceProblem.PriceRequired], required);
        Assert.Empty(optional);
    }

    /// <summary>
    /// Negative prices, a sale that ends when it starts, and each problem in the editor's order.
    /// </summary>
    [Fact]
    public void Check_WhenEveryValueIsNegative_ReturnsEachProblemInTheEditorsOrder()
    {
        // Act
        var problems = ProductPricingRules.Check(-1m, priceRequired: true, -1m, -1m, _start, _start);

        // Assert
        Assert.Equal(
            [ProductPriceProblem.NegativePrice, ProductPriceProblem.NegativeCompareAtPrice, ProductPriceProblem.NegativeSalePrice, ProductPriceProblem.SaleEndsBeforeStart],
            problems);
    }

    /// <summary>
    /// A sale price equal to or above the price is refused, and only when both are set.
    /// </summary>
    [Theory]
    [InlineData(20.0, 20.0, true)]
    [InlineData(20.0, 25.0, true)]
    [InlineData(20.0, 19.99, false)]
    [InlineData(null, 25.0, false)]
    public void Check_WhenTheSalePriceIsNotBelowThePrice_RefusesIt(double? price, double salePrice, bool refused)
    {
        // Act
        var problems = ProductPricingRules.Check((decimal?)price, priceRequired: false, null, (decimal)salePrice, null, null);

        // Assert
        Assert.Equal(refused, problems.Contains(ProductPriceProblem.SaleNotBelowPrice));
    }

    /// <summary>
    /// A sale with only a start or only an end is fine; one that ends before it starts is refused.
    /// </summary>
    [Fact]
    public void Check_ChecksTheSaleDatesOnlyWhenBothAreSet()
    {
        // Act
        var startOnly = ProductPricingRules.Check(20m, priceRequired: true, null, null, _start, null);
        var endOnly = ProductPricingRules.Check(20m, priceRequired: true, null, null, null, _start);
        var backwards = ProductPricingRules.Check(20m, priceRequired: true, null, null, _start, _start.AddMinutes(-1));

        // Assert
        Assert.Empty(startOnly);
        Assert.Empty(endOnly);
        Assert.Equal([ProductPriceProblem.SaleEndsBeforeStart], backwards);
    }

    /// <summary>
    /// A currency code is saved trimmed and in capitals, and a blank one as none.
    /// </summary>
    [Theory]
    [InlineData(" usd ", "USD")]
    [InlineData("Eur", "EUR")]
    [InlineData("  ", null)]
    [InlineData(null, null)]
    public void NormalizeCurrencyCode_TrimsAndCapitalizesTheCode(string code, string expected)
    {
        // Act
        var normalized = ProductPricingRules.NormalizeCurrencyCode(code);

        // Assert
        Assert.Equal(expected, normalized);
    }
}
