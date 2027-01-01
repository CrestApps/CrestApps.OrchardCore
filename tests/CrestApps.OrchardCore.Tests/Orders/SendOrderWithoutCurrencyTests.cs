using System.Security.Claims;
using System.Text.Encodings.Web;
using CrestApps.OrchardCore.Commerce.Emails;
using CrestApps.OrchardCore.Orders.AI;
using CrestApps.OrchardCore.Orders.Controllers;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.DisplayManagement.Notify;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Orders;

/// <summary>
/// Staff, or their assistant, send an order stored without a currency before the update reached it. It gets its currency, and is
/// committed with it, before anything is emailed.
/// </summary>
public sealed class SendOrderWithoutCurrencyTests
{
    private static readonly DateTime _now = new(2026, 11, 15, 12, 0, 0, DateTimeKind.Utc);

    private readonly Order _order = OrderCurrencyFixture.NewOrder();
    private readonly OrderCurrencyFixture _currencies = new();
    private readonly Mock<IOrderStore> _orders = new();
    private readonly Mock<ISession> _session = new();
    private readonly Mock<ICommerceEmailSender> _email = new();
    private readonly List<string> _events = [];

    public SendOrderWithoutCurrencyTests()
    {
        _order.CustomerEmail = "pat@example.com";
        _order.Invoice.SentUtc = null;
        _orders.Setup(store => store.FindByIdAsync(_order.ItemId, It.IsAny<CancellationToken>())).ReturnsAsync(_order);
        _session
            .Setup(value => value.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Callback(() => _events.Add($"committed {_order.Currency}".TrimEnd()))
            .Returns(Task.CompletedTask);
        _email
            .Setup(sender => sender.SendAsync(It.IsAny<CommerceEmail>(), It.IsAny<Func<CancellationToken, Task<CommerceEmailContent>>>(), It.IsAny<CancellationToken>()))
            .Callback(() => _events.Add("emailed"))
            .ReturnsAsync(true);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ItsCurrencyIsCommitted_BeforeItIsEmailed(bool byAssistant)
    {
        // Act
        await SendAsync(byAssistant);

        // Assert
        Assert.Equal((OrderCurrencyFixture.ProductCurrency, _now), (_order.Currency, _order.Invoice.SentUtc));
        Assert.Contains("emailed", _events);
        Assert.Equal($"committed {OrderCurrencyFixture.ProductCurrency}", _events[_events.IndexOf("emailed") - 1]);
    }

    /// <summary>
    /// The update writes the same order at that moment. Nothing was sent, and the answer says so.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WhenTheUpdateWritesItAtTheSameMoment_NothingIsEmailed(bool byAssistant)
    {
        // Arrange: only the commit of the currency collides.
        _session
            .Setup(value => value.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .Returns(() => _order.Currency is null ? Task.CompletedTask : Task.FromException(new ConcurrencyException(new Document())));

        // Act
        var answer = await SendAsync(byAssistant);

        // Assert
        Assert.Contains("changed at the same moment", answer, StringComparison.Ordinal);
        Assert.DoesNotContain("emailed", _events);
        Assert.Null(_order.Invoice.SentUtc);
    }

    // Sends the order and returns what the sender is told.
    private async Task<string> SendAsync(bool byAssistant)
    {
        var drafts = new DraftOrderService(null, Mock.Of<IOrderService>(), _orders.Object, Mock.Of<IOrderLinkService>(), null, new ServiceCollection().BuildServiceProvider(), HtmlEncoder.Default, new StubClock(_now), new PassThroughStringLocalizer<DraftOrderService>(), _email.Object);

        if (byAssistant)
        {
            var services = AgentToolTestContext.CreateServices(signedIn: true);
            services.AddSingleton(_orders.Object);
            services.AddSingleton(_session.Object);
            services.AddSingleton(_currencies.Create());
            services.AddSingleton(drafts);
            services.AddSingleton<OrdersToolScope>();

            return await AgentToolTestContext.InvokeAsync(new SendOrderInvoiceTool(), services.BuildServiceProvider(), new() { ["orderId"] = _order.ItemId });
        }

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
        localizer.Setup(value => value[It.IsAny<string>(), It.IsAny<object[]>()]).Returns((string name, object[] arguments) => new LocalizedHtmlString(name, name, false, arguments));

        var controller = new DraftOrdersAdminController(_orders.Object, drafts, null, authorization.Object, notifier.Object, _session.Object, null, null, localizer.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };

        Assert.Equal("Detail", Assert.IsType<RedirectToActionResult>(await controller.SendInvoice(_order.ItemId, _currencies.Create())).ActionName);

        return string.Join(" ", told);
    }
}
