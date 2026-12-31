using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Carts.Core.Models;
using CrestApps.OrchardCore.Carts.Core.Services;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Orders.AI;
using CrestApps.OrchardCore.Orders.Controllers;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.Orders.ViewModels;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Users;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Orders;

/// <summary>
/// Saving a draft closes the page its buyer has open, which commits. When the buyer's payment changes at that
/// moment, the commit fails, and staff, or their assistant, are told to try again.
/// </summary>
public sealed class MoveDraftCollisionTests
{
    private readonly OrderCurrencyFixture _fixture = new();
    private readonly Mock<ISession> _session = new();
    private readonly DraftOrderService _drafts;

    public MoveDraftCollisionTests()
    {
        var draft = OrderCurrencyFixture.NewOrder();
        draft.Currency = "USD";
        draft.CustomerEmail = "pat@example.com";
        _fixture.AddCheckout("USD");
        _fixture.Orders.Setup(store => store.FindByIdAsync(draft.ItemId, It.IsAny<CancellationToken>())).ReturnsAsync(draft);

        var carts = new Mock<ICartService>();
        carts
            .Setup(service => service.PriceAsync(It.IsAny<Cart>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Cart cart, CancellationToken _) => new CartPricing
            {
                Cart = cart,
                Currency = "EUR",
                Lines = [new CartLinePricing { Line = cart.Lines[0], Title = "Wool blanket", Price = new PriceResult(20m, "EUR", 1), UnitPrice = 20m }],
            });

        var engine = new Mock<ICheckoutEngine>();
        engine
            .Setup(value => value.CloseUnpaidAsync("checkout-1", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ConcurrencyException(new Document()));

        var payments = new OrderPayments(_fixture.Payments, Mock.Of<IPaymentRefundStore>(), Mock.Of<ICheckoutPaymentProviderResolver>(), _fixture.Checkouts);
        var services = new ServiceCollection().AddSingleton(new OrderOpenCheckouts(payments, _fixture.Checkouts, new ServiceCollection().AddSingleton(engine.Object).BuildServiceProvider())).BuildServiceProvider();
        var users = new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);

        _drafts = new DraftOrderService(carts.Object, Mock.Of<IOrderService>(MockBehavior.Strict), _fixture.Orders.Object, null, users.Object, services, null, new StubClock(OrderCurrencyFixture.Now), new PassThroughStringLocalizer<DraftOrderService>(), null);
    }

    [Fact]
    public async Task Staff_AreSentBackToTheForm_AndToldToTryAgain()
    {
        // Arrange
        var told = new List<string>();
        var notifier = new Mock<INotifier>();
        notifier
            .Setup(value => value.AddAsync(It.IsAny<NotifyType>(), It.IsAny<LocalizedHtmlString>()))
            .Callback((NotifyType _, LocalizedHtmlString message) => told.Add(message.Value))
            .Returns(ValueTask.CompletedTask);

        var authorization = new Mock<IAuthorizationService>();
        authorization
            .Setup(value => value.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync(AuthorizationResult.Success());

        var localizer = new Mock<IHtmlLocalizer<DraftOrdersAdminController>>();
        localizer.Setup(value => value[It.IsAny<string>()]).Returns((string name) => new LocalizedHtmlString(name, name));

        var controller = new DraftOrdersAdminController(_fixture.Orders.Object, _drafts, null, authorization.Object, notifier.Object, _session.Object, Mock.Of<IDisplayManager<DraftOrderEditViewModel>>(), Mock.Of<IUpdateModelAccessor>(), localizer.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };
        var model = new DraftOrderEditViewModel
        {
            CustomerEmail = "pat@example.com",
            ShownCurrency = "EUR",
            Lines = [new DraftOrderLineViewModel { LineId = "new", ContentItemId = "blanket", Quantity = 1 }],
        };

        // Act
        var result = await controller.EditPost("order-1", model, submit: "save");

        // Assert
        Assert.Equal(nameof(DraftOrdersAdminController.Edit), Assert.IsType<RedirectToActionResult>(result).ActionName);
        Assert.Equal(["The order or its stock changed at the same moment. Nothing was saved; try again."], told);
        _session.Verify(value => value.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task TheAssistant_IsToldToTryAgain()
    {
        // Arrange
        var services = AgentToolTestContext.CreateServices(signedIn: true);
        services.AddSingleton(_fixture.Orders.Object);
        services.AddSingleton(_session.Object);
        services.AddSingleton(_drafts);
        services.AddSingleton<OrdersToolScope>();

        // Act
        var answer = await AgentToolTestContext.InvokeAsync(new SaveDraftOrderTool(), services.BuildServiceProvider(), new()
        {
            ["orderId"] = "order-1",
            ["currency"] = "EUR",
            ["lines"] = JsonElement.Parse("""[{ "productId": "blanket", "quantity": 1 }]"""),
        });

        // Assert
        Assert.StartsWith("Nothing was saved: the order or its stock changed at the same moment.", answer, StringComparison.Ordinal);
        _session.Verify(value => value.CancelAsync(), Times.Once);
    }
}
