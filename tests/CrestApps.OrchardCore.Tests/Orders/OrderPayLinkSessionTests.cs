using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Orders.Controllers;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.DisplayManagement;
using OrchardCore.Modules;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Orders;

/// <summary>
/// SEC-C17g: following an order's pay link again (a link scanner, a mail client's preview, a second click) reuses the
/// checkout it opened, so GET requests can't pile up checkout sessions.
/// </summary>
public sealed class OrderPayLinkSessionTests
{
    [Fact]
    public async Task Guest_OpenedTwice_StartsOneCheckout()
    {
        // Arrange
        var order = new Order { ItemId = "order-1", Status = OrderStatus.Draft, Invoice = new OrderInvoice(), Currency = "USD" };
        CheckoutSession started = null;
        var starts = 0;

        var engine = new Mock<ICheckoutEngine>();
        engine.Setup(value => value.StartAsync(It.IsAny<StartCheckoutRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                starts++;

                return started = new CheckoutSession { SessionId = "session-" + starts, Status = CheckoutSessionStatus.Pending, ReferenceType = CheckoutReferenceTypes.Order, ReferenceId = order.ItemId };
            });

        var sessions = new Mock<ICheckoutSessionStore>();
        sessions.Setup(value => value.ListByReferenceAsync(CheckoutReferenceTypes.Order, order.ItemId, It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        sessions.Setup(value => value.GetByReferenceAsync(CheckoutReferenceTypes.Order, order.ItemId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => started);

        // The browser that opened it owns it, so the ownership-checked read finds it.
        sessions.Setup(value => value.GetAsync(It.IsAny<string>(), CheckoutSessionStatus.Pending, It.IsAny<CancellationToken>()))
            .ReturnsAsync((string sessionId, CheckoutSessionStatus _, CancellationToken _) => started?.SessionId == sessionId ? started : null);

        var controller = CreateController(order, engine.Object, sessions.Object);

        // Act
        await controller.Guest("token");
        await controller.Guest("token");

        // Assert
        Assert.Equal(1, starts);
    }

    /// <summary>
    /// SEC-C17g (review): a link scanner, a mail preview or the buyer's other device opened the link first. The checkout
    /// it started belongs to that client, so sending the buyer to it gave them a 404 until it expired, a day later. The
    /// buyer gets a checkout of their own.
    /// </summary>
    [Fact]
    public async Task Guest_AfterAnotherClientOpenedTheLink_StartsTheBuyerTheirOwnCheckout()
    {
        // Arrange
        var order = new Order { ItemId = "order-1", Status = OrderStatus.Draft, Invoice = new OrderInvoice(), Currency = "USD" };
        var foreign = new CheckoutSession { SessionId = "scanner-session", Status = CheckoutSessionStatus.Pending, ReferenceType = CheckoutReferenceTypes.Order, ReferenceId = order.ItemId };
        var starts = 0;

        var engine = new Mock<ICheckoutEngine>();
        engine.Setup(value => value.StartAsync(It.IsAny<StartCheckoutRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new CheckoutSession { SessionId = "buyer-session-" + ++starts, Status = CheckoutSessionStatus.Pending });

        var sessions = new Mock<ICheckoutSessionStore>();
        sessions.Setup(value => value.ListByReferenceAsync(CheckoutReferenceTypes.Order, order.ItemId, It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        sessions.Setup(value => value.GetByReferenceAsync(CheckoutReferenceTypes.Order, order.ItemId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(foreign);

        // This browser doesn't own the scanner's checkout: the ownership-checked read doesn't find it.
        sessions.Setup(value => value.GetAsync(It.IsAny<string>(), CheckoutSessionStatus.Pending, It.IsAny<CancellationToken>()))
            .ReturnsAsync((CheckoutSession)null);

        var controller = CreateController(order, engine.Object, sessions.Object);

        // Act
        var result = await controller.Guest("token");

        // Assert
        Assert.Equal(1, starts);
        Assert.Equal("buyer-session-1", Assert.IsType<RedirectToRouteResult>(result).RouteValues["sessionId"]);
    }

    /// <summary>
    /// A checkout opened before the order got its currency bills the store's. The buyer gets one that bills the order's,
    /// unless a payment in the old one may take the money already, rather than being only opened. The old one is closed, so it
    /// doesn't keep what it holds, such as the use of a promotion code.
    /// </summary>
    [Theory]
    [InlineData("USD", false, "opened-before")]
    [InlineData("CAD", false, "new")]
    [InlineData("CAD", true, "opened-before")]
    public async Task Guest_WithACheckoutThatBillsAnotherCurrency_StartsANewOne(string billed, bool isSettling, string expected)
    {
        // Arrange
        var order = new Order { ItemId = "order-1", Status = OrderStatus.AwaitingPayment, CheckoutSessionId = "opened-before", Invoice = new OrderInvoice(), Currency = "USD" };
        var currencies = new OrderCurrencyFixture();
        currencies.AddCheckout(billed, "opened-before");

        await currencies.AddPaymentAsync(billed, PaymentAttemptState.Pending, "opened-before", isSettling);

        var engine = new Mock<ICheckoutEngine>();
        engine.Setup(value => value.StartAsync(It.IsAny<StartCheckoutRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CheckoutSession { SessionId = "new", Status = CheckoutSessionStatus.Pending });

        // Act
        var result = await CreateController(order, engine.Object, currencies.Checkouts, currencies).Guest("token");

        // Assert
        Assert.Equal(expected, Assert.IsType<RedirectToRouteResult>(result).RouteValues["sessionId"]);
        engine.Verify(value => value.CloseUnpaidAsync("opened-before", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Exactly(expected == "new" ? 1 : 0));
    }

    /// <summary>
    /// No checkout starts for an order without a currency: its page tells the buyer to contact the store. It's listed for staff
    /// then, also when they sent its link by hand rather than by e-mail.
    /// </summary>
    [Fact]
    public async Task Guest_WithAnOrderWithoutACurrency_IsSentToItsPage()
    {
        // Arrange
        var order = new Order { ItemId = "order-1", Status = OrderStatus.Draft, Invoice = new OrderInvoice(), CreatedUtc = OrderCurrencyFixture.OrderedUtc, Lines = [OrderCurrencyFixture.NewLine("changed")] };
        var engine = new Mock<ICheckoutEngine>(MockBehavior.Strict);
        var currencies = new OrderCurrencyFixture();

        // Act
        var result = await CreateController(order, engine.Object, Mock.Of<ICheckoutSessionStore>(), currencies).Guest("token");

        // Assert
        Assert.Equal(PaymentIssueKinds.OrderWithoutCurrency, Assert.Single(currencies.Issues).Kind);
        Assert.Equal("/orders/view/token", Assert.IsType<RedirectResult>(result).Url);
    }

    /// <summary>
    /// The update writes the order's currency while its buyer opens the link. The link is opened again, on the order as it is
    /// then, rather than answered with an error.
    /// </summary>
    [Fact]
    public async Task Guest_WhoComesWhenTheUpdateWritesTheOrder_OpensTheLinkAgain()
    {
        // Arrange
        var order = OrderCurrencyFixture.NewOrder();
        var session = new Mock<ISession>();
        session.Setup(value => value.SaveChangesAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new ConcurrencyException(new Document()));
        var controller = CreateController(order, new Mock<ICheckoutEngine>(MockBehavior.Strict).Object, Mock.Of<ICheckoutSessionStore>(), session: session.Object);
        controller.Request.Path = "/orders/view/token/pay";

        // Act
        var result = await controller.Guest("token");

        // Assert
        Assert.Equal("/orders/view/token/pay", Assert.IsType<LocalRedirectResult>(result).Url);
    }

    /// <summary>
    /// The buyer's payment in the old checkout changes in the moment it's closed. The link is opened again rather than answered
    /// with an error.
    /// </summary>
    [Fact]
    public async Task Guest_WhosePaymentChangesWhileTheOldCheckoutIsClosed_OpensTheLinkAgain()
    {
        // Arrange
        var order = new Order { ItemId = "order-1", Status = OrderStatus.AwaitingPayment, CheckoutSessionId = "opened-before", Invoice = new OrderInvoice(), Currency = "USD" };
        var currencies = new OrderCurrencyFixture();
        currencies.AddCheckout("CAD", "opened-before");

        var engine = new Mock<ICheckoutEngine>(MockBehavior.Strict);
        engine.Setup(value => value.CloseUnpaidAsync("opened-before", It.IsAny<string>(), It.IsAny<CancellationToken>())).ThrowsAsync(new ConcurrencyException(new Document()));
        var controller = CreateController(order, engine.Object, currencies.Checkouts, currencies);
        controller.Request.Path = "/orders/view/token/pay";

        // Act
        var result = await controller.Guest("token");

        // Assert
        Assert.Equal("/orders/view/token/pay", Assert.IsType<LocalRedirectResult>(result).Url);
    }

    private static OrderPayController CreateController(Order order, ICheckoutEngine engine, ICheckoutSessionStore sessions, OrderCurrencyFixture currencies = null, ISession session = null)
    {
        var orders = new Mock<IOrderStore>();
        orders.Setup(store => store.FindByIdAsync(order.ItemId, It.IsAny<CancellationToken>())).ReturnsAsync(order);

        var links = new Mock<IOrderLinkService>();
        links.Setup(service => service.GetOrderId("token")).Returns(order.ItemId);

        var services = new ServiceCollection()
            .AddSingleton(orders.Object)
            .AddSingleton(links.Object)
            .AddSingleton(engine)
            .AddSingleton(sessions)
            .AddSingleton((currencies ??= new OrderCurrencyFixture()).Create())
            .AddSingleton(currencies.CreateIssues())
            .AddSingleton(new OrderPayments(currencies.Payments, Mock.Of<IPaymentRefundStore>(), Mock.Of<ICheckoutPaymentProviderResolver>(), sessions))
            .AddSingleton<OrderOpenCheckouts>()
            .AddSingleton(session ?? Mock.Of<ISession>())
            .AddSingleton(Mock.Of<IAuthorizationService>())
            .AddSingleton(Mock.Of<IShapeFactory>())
            .AddSingleton(Mock.Of<IClock>(clock => clock.UtcNow == new DateTime(2026, 10, 20, 12, 0, 0, DateTimeKind.Utc)))
            .AddSingleton<global::CrestApps.OrchardCore.Orders.Services.OrderPayLinks>()
            .AddSingleton(Mock.Of<global::CrestApps.OrchardCore.Throttling.IAttemptLimiter>(limiter => limiter.AcquireAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()) == Task.FromResult(global::CrestApps.OrchardCore.Throttling.AttemptLimitResult.Unlimited)))
            .BuildServiceProvider();

        var controller = ActivatorUtilities.CreateInstance<OrderPayController>(services);
        var url = new Mock<IUrlHelper>();

        url.Setup(helper => helper.RouteUrl(It.IsAny<UrlRouteContext>())).Returns("/orders/view/token");
        controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { RequestServices = services } };
        controller.Url = url.Object;

        return controller;
    }
}
