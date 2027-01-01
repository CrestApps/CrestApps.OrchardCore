using CrestApps.OrchardCore.Carts.Core.Models;
using CrestApps.OrchardCore.Carts.Core.Services;
using CrestApps.OrchardCore.Products.Core.Models;
using Microsoft.Extensions.Localization;
using Moq;

namespace CrestApps.OrchardCore.Tests.Carts;

/// <summary>
/// A cart whose lines were changed, such as an agent's items, is priced in their own currency when they are all sold in
/// another than the one the cart kept, not refused for the sake of lines that are gone.
/// </summary>
public sealed class CartServiceExtensionsTests
{
    [Theory]
    [InlineData(null, "USD", "USD", 1)]
    [InlineData("EUR", "EUR", "EUR", 1)]
    [InlineData("EUR", "USD", "USD", 2)]
    [InlineData("EUR", null, "EUR", 1)]
    public async Task ChangedLines_ArePricedInTheKeptCurrency_UnlessTheyAreAllSoldInAnother(string kept, string lineCurrency, string expected, int pricings)
    {
        // Arrange: as the cart service prices a cart, in its own currency when it has one and else in its first price's. The
        // line is short of stock, which says nothing about its currency.
        var carts = new Mock<ICartService>();
        carts
            .Setup(service => service.PriceAsync(It.IsAny<Cart>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Cart cart, CancellationToken _) =>
            {
                var currency = cart.Currency ?? lineCurrency;

                return new CartPricing
                {
                    Cart = cart,
                    Currency = currency,
                    Lines =
                    [
                        new CartLinePricing
                        {
                            Line = cart.Lines[0],
                            Price = lineCurrency is null ? null : new PriceResult(20m, lineCurrency, 1),
                            Problem = new LocalizedString("Problem", "Only 1 left."),
                        },
                    ],
                };
            });
        var cart = new Cart { ItemId = "cart-1", Currency = kept, Lines = [new CartLine { LineId = "line-1", ContentItemId = "blanket", Quantity = 1 }] };

        // Act
        var pricing = await carts.Object.PriceOrChangeCurrencyAsync(cart, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, pricing.Currency);
        carts.Verify(service => service.PriceAsync(It.IsAny<Cart>(), It.IsAny<CancellationToken>()), Times.Exactly(pricings));
    }
}
