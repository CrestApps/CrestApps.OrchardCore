using System.Security.Claims;
using CrestApps.OrchardCore.Carts.Core.Models;
using CrestApps.OrchardCore.Carts.Core.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Orders.Controllers;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.Orders.ViewModels;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Throttling;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Moq;
using OrchardCore.DisplayManagement;
using OrchardCore.Modules;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Tests.Orders;

/// <summary>
/// #1801: a buyer over the limit on checkouts started read a JSON text in place of a page. The page says so and when to
/// try again, keeps what they typed, and starts nothing.
/// </summary>
public sealed class RefusedOrderPagesTests
{
    private const string OrderPage = "/order";
    private const string PayPage = "/order/pay";

    private readonly Mock<IOrderService> _orders = new(MockBehavior.Strict);
    private readonly Mock<ICheckoutEngine> _engine = new(MockBehavior.Strict);

    [Fact]
    public async Task Cart_Refused_ShowsTheCartPage_AndPlacesNoOrder()
    {
        // Arrange
        var cart = Mock.Of<IShape>();
        var controller = new CartCheckoutController(CreateCartCheckout(), Mock.Of<ICartPageBuilder>(builder => builder.BuildAsync(It.IsAny<CancellationToken>()) == Task.FromResult(cart)), new ModelShapeFactory(), new RecordingNotifier(), new EchoHtmlLocalizer<CartCheckoutController>());
        Prepare(controller);

        // Act
        var result = await controller.Checkout();

        // Assert
        var model = Assert.IsAssignableFrom<CartCheckoutRefusedViewModel>(Assert.IsType<ViewResult>(result).Model);

        RefusedAttempts.AssertRefused(controller.HttpContext);
        Assert.Equal(RefusedAttempts.Minutes, model.MinutesToWait);
        Assert.Same(cart, model.Cart);
    }

    [Fact]
    public async Task Quote_Refused_ShowsTheFormWithWhatWasTyped_AndMakesNoRequest()
    {
        // Arrange
        var quotes = new QuoteService(null, _orders.Object, null, null, SiteServiceFactory.Create(new OrderSettings { AllowQuoteRequests = true }), null, null, null, new PassThroughStringLocalizer<QuoteService>());
        var controller = new QuotesController(quotes, null, new RecordingNotifier(), new ModelShapeFactory(), new EchoHtmlLocalizer<QuotesController>(), RecipeRoundTrip.Localizer<QuotesController>());
        Prepare(controller, "ana");

        // Act
        var result = await controller.RequestQuotePost(new QuoteRequestViewModel { Message = "Fifty bags.", PurchaseOrderNumber = "PO-2041" }, RefusedAttempts.CreateLimiter());

        // Assert
        var view = Assert.IsType<ViewResult>(result);
        var form = Assert.IsAssignableFrom<QuoteRequestViewModel>(view.Model);

        RefusedAttempts.AssertRefused(controller.HttpContext);
        Assert.Equal("Request", view.ViewName);
        Assert.Equal("Fifty bags.", form.Message);
        Assert.Equal("PO-2041", form.PurchaseOrderNumber);
        Assert.Contains("Try again in 30 minutes.", Assert.Single(form.Problems), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PayLink_Refused_LeadsBackToItselfAndToTheOrder_AndStartsNoCheckout(bool fromTheAccount)
    {
        // Arrange
        var controller = CreatePayController(new OrderInvoice { SentUtc = new DateTime(2026, 10, 19, 12, 0, 0, DateTimeKind.Utc) });

        // Act
        var result = fromTheAccount ? await controller.Account("order-1") : await controller.Guest("token");

        // Assert
        var model = Assert.IsAssignableFrom<OrderPayRefusedViewModel>(Assert.IsType<ViewResult>(result).Model);

        RefusedAttempts.AssertRefused(controller.HttpContext);
        Assert.Equal(RefusedAttempts.Minutes, model.MinutesToWait);
        Assert.Equal(PayPage, model.PayUrl);
        Assert.Equal(OrderPage, model.OrderUrl);
    }

    /// <summary>
    /// The order's page doesn't open before the store sent the order, so a link to it would lead nowhere.
    /// </summary>
    [Fact]
    public async Task PayLink_Refused_BeforeTheStoreSentTheOrder_HasNoLinkToTheOrder()
    {
        // Arrange
        var controller = CreatePayController(new OrderInvoice());

        // Act
        var result = await controller.Guest("token");

        // Assert
        var model = Assert.IsAssignableFrom<OrderPayRefusedViewModel>(Assert.IsType<ViewResult>(result).Model);

        Assert.Equal(PayPage, model.PayUrl);
        Assert.Null(model.OrderUrl);
    }

    /// <summary>
    /// The buyer's account opens an order that isn't sent when it was approved or is a quote, where the order's own link
    /// doesn't.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PayLink_Refused_ForAnApprovedOrderThatWasNeverSent_LeadsToTheOrderInTheAccountOnly(bool fromTheAccount)
    {
        // Arrange
        var controller = CreatePayController(new OrderInvoice(), approval: new OrderApproval { Status = OrderApprovalStatus.Approved });

        // Act
        var result = fromTheAccount ? await controller.Account("order-1") : await controller.Guest("token");

        // Assert
        var model = Assert.IsAssignableFrom<OrderPayRefusedViewModel>(Assert.IsType<ViewResult>(result).Model);

        Assert.Equal(fromTheAccount ? OrderPage : null, model.OrderUrl);
    }

    /// <summary>
    /// A refusal tells nothing to somebody whose link or account doesn't open the order: they are told it isn't there, as
    /// before, and use up nobody's checkouts.
    /// </summary>
    [Fact]
    public async Task PayLink_ThatOpensNoOrderOfTheVisitor_IsNotFound_BeforeTheLimit()
    {
        // Arrange
        var controller = CreatePayController(new OrderInvoice(), userName: "ben");

        // Act
        var otherToken = await controller.Guest("altered");
        var otherAccount = await controller.Account("order-1");

        // Assert
        Assert.IsType<NotFoundResult>(otherToken);
        Assert.IsType<NotFoundResult>(otherAccount);
        Assert.Equal(StatusCodes.Status200OK, controller.HttpContext.Response.StatusCode);
    }

    private CartCheckoutService CreateCartCheckout()
    {
        var cart = new Cart();
        var carts = new Mock<ICartService>();
        carts.Setup(service => service.GetCurrentAsync(It.IsAny<CancellationToken>())).ReturnsAsync(cart);
        carts.Setup(service => service.PriceAsync(cart, It.IsAny<CancellationToken>())).ReturnsAsync(new CartPricing
        {
            Cart = cart,
            Currency = "USD",
            Lines = [new CartLinePricing { Line = new CartLine { Quantity = 1 }, UnitPrice = 10m, LineTotal = 10m }],
        });

        return new CartCheckoutService(
            carts.Object,
            _orders.Object,
            _engine.Object,
            new UserManager<IUser>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null),
            Mock.Of<global::YesSql.ISession>(),
            Mock.Of<IServiceProvider>(),
            RefusedAttempts.CreateLimiter(),
            new PassThroughStringLocalizer<CartCheckoutService>());
    }

    private OrderPayController CreatePayController(OrderInvoice invoice, string userName = "ana", OrderApproval approval = null)
    {
        var order = new Order { ItemId = "order-1", UserId = "ana", Status = OrderStatus.Draft, Invoice = invoice, Approval = approval, Currency = "USD" };
        var orders = new Mock<IOrderStore>();
        orders.Setup(store => store.FindByIdAsync("order-1", It.IsAny<CancellationToken>())).ReturnsAsync(order);
        var links = Mock.Of<IOrderLinkService>(service => service.GetOrderId("token") == "order-1");
        var authorization = new Mock<IAuthorizationService>();
        authorization.Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>())).ReturnsAsync(AuthorizationResult.Success());

        var controller = new OrderPayController(
            orders.Object,
            links,
            _engine.Object,
            Mock.Of<ICheckoutSessionStore>(),
            authorization.Object,
            new OrderPayLinks(Mock.Of<IServiceProvider>(), Mock.Of<IClock>(clock => clock.UtcNow == new DateTime(2026, 10, 20, 12, 0, 0, DateTimeKind.Utc))),
            currencies: null,
            issues: null,
            openCheckouts: null,
            session: null,
            RefusedAttempts.CreateLimiter(),
            new ModelShapeFactory());

        Prepare(controller, userName);

        return controller;
    }

    private static void Prepare(Controller controller, string userName = null)
    {
        var httpContext = RefusedAttempts.CreateRequest();

        if (userName is not null)
        {
            httpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userName)], "Test"));
        }

        var url = new Mock<IUrlHelper>();
        url.Setup(helper => helper.RouteUrl(It.IsAny<UrlRouteContext>())).Returns((UrlRouteContext context) => context.RouteName.EndsWith("Pay", StringComparison.Ordinal) ? PayPage : OrderPage);

        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.Url = url.Object;
        controller.TempData = Mock.Of<ITempDataDictionary>();
    }
}
