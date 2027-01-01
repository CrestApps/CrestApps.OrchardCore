using CrestApps.OrchardCore.Carts.Core;
using CrestApps.OrchardCore.Carts.Core.Models;
using CrestApps.OrchardCore.Carts.Core.Services;
using CrestApps.OrchardCore.Carts.Services;
using CrestApps.OrchardCore.Carts.ViewModels;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Moq;

namespace CrestApps.OrchardCore.Tests.Carts;

/// <summary>
/// The cart page's content is the same whichever module answers with it: Carts itself, or one that refused a post from it.
/// </summary>
public sealed class CartPageBuilderTests
{
    [Theory]
    [InlineData("/cart/checkout")]
    [InlineData(null)]
    public async Task BuildAsync_ShowsTheVisitorsCart_ItsCheckout_AndWhatElseCanBeDoneWithIt(string checkoutUrl)
    {
        // Arrange
        var cart = new Cart();
        var pricing = new CartPricing { Cart = cart, Currency = "USD" };
        var quote = new CartAction("Request a quote", "/cart/quote");
        var booking = new CartAction("Request to book", "/bookings/request");

        var carts = new Mock<ICartService>();
        carts.Setup(service => service.GetCurrentAsync(It.IsAny<CancellationToken>())).ReturnsAsync(cart);
        carts.Setup(service => service.PriceAsync(cart, It.IsAny<CancellationToken>())).ReturnsAsync(pricing);

        // No module checks carts out when there is no such route.
        var links = new Mock<LinkGenerator>();
        links.Setup(generator => generator.GetPathByAddress(It.IsAny<HttpContext>(), It.Is<RouteValuesAddress>(address => address.RouteName == CartConstants.RouteNames.Checkout), It.IsAny<RouteValueDictionary>(), It.IsAny<RouteValueDictionary>(), It.IsAny<PathString?>(), It.IsAny<FragmentString>(), It.IsAny<LinkOptions>()))
            .Returns(checkoutUrl);

        var builder = new CartPageBuilder(
            carts.Object,
            [CreateProvider(pricing, quote), CreateProvider(pricing, booking)],
            new ModelShapeFactory(),
            new HttpContextAccessor { HttpContext = new DefaultHttpContext() },
            links.Object);

        // Act
        var shape = await builder.BuildAsync(TestContext.Current.CancellationToken);

        // Assert
        var model = Assert.IsAssignableFrom<CartViewModel>(shape);

        Assert.Equal("Cart", shape.Metadata.Type);
        Assert.Same(pricing, model.Pricing);
        Assert.Equal(checkoutUrl, model.CheckoutUrl);
        Assert.Equal([quote, booking], model.Actions);
    }

    private static ICartActionProvider CreateProvider(CartPricing pricing, CartAction action)
        => Mock.Of<ICartActionProvider>(provider => provider.GetActionsAsync(pricing, It.IsAny<CancellationToken>()) == Task.FromResult<IReadOnlyList<CartAction>>(new[] { action }));
}
