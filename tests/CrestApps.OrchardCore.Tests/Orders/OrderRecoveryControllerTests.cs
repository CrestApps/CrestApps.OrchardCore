using CrestApps.OrchardCore.Carts.Core.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Orders.Controllers;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Moq;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.Tests.Orders;

/// <summary>
/// The link of a recovery email leads back to the checkout the buyer left. One that bills another currency than its order can't
/// be paid any more, so an order the store made opens on its pay page, at the prices it was made with.
/// </summary>
public sealed class OrderRecoveryControllerTests
{
    [Theory]
    [InlineData("EUR", "EUR", null)]
    [InlineData("EUR", "CAD", "https://store.test/orders/view/token/pay")]
    [InlineData(null, "EUR", null)]
    [InlineData(null, "CAD", "https://store.test/orders/view/token/pay")]
    public async Task ACheckoutThatBillsAnotherCurrency_OpensTheOrdersPayPage(string currency, string billed, string expectedUrl)
    {
        // Arrange: the update may not have reached the order, which gets EUR from its product then.
        var order = OrderCurrencyFixture.NewOrder(OrderStatus.AwaitingPayment);
        order.Currency = currency;

        var fixture = new OrderCurrencyFixture();
        fixture.AddCheckout(billed);

        var orders = new Mock<IOrderStore>();
        orders.Setup(store => store.FindByIdAsync(order.ItemId, It.IsAny<CancellationToken>())).ReturnsAsync(order);

        var orderLinks = new Mock<IOrderLinkService>();
        orderLinks.Setup(service => service.CreatePayUrlAsync(order)).ReturnsAsync("https://store.test/orders/view/token/pay");

        var tokens = SignedLinkDoubles.Tokens(new EphemeralDataProtectionProvider());
        var links = new CheckoutRecoveryLinks(tokens, siteUrlGenerator: null);
        var controller = new OrderRecoveryController(orders.Object, links, fixture.Checkouts, new Mock<ICartService>(MockBehavior.Strict).Object, fixture.Create(), orderLinks.Object, Mock.Of<INotifier>(), Mock.Of<IHtmlLocalizer<OrderRecoveryController>>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };

        // Act
        var result = await controller.Resume(tokens.Protect("CrestApps.OrchardCore.Orders.Recovery", order.ItemId, TimeSpan.FromDays(1)));

        // Assert
        if (expectedUrl is null)
        {
            Assert.Equal("checkout-1", Assert.IsType<RedirectToRouteResult>(result).RouteValues["sessionId"]);
        }
        else
        {
            Assert.Equal(expectedUrl, Assert.IsType<RedirectResult>(result).Url);
        }
    }
}
