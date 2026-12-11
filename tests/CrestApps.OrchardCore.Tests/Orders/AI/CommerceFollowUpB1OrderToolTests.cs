using System.Security.Claims;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Commerce.Emails;
using CrestApps.OrchardCore.Numbering;
using CrestApps.OrchardCore.Orders;
using CrestApps.OrchardCore.Orders.AI;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Customers;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Email;
using OrchardCore.Entities;
using OrchardCore.Infrastructure;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;
using YesSqlSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Orders.AI;

/// <summary>
/// The order tools of the follow-up to PR 1334 (issue #1412, group B1): the sales summary sums each currency apart in the
/// site's days; the recovery email goes out once through the service the background task uses; the self-service tools
/// need View own orders and treat someone else's order as not found; and the guest lookups never return the order's
/// page link and answer the same whatever the email.
/// </summary>
public sealed class CommerceFollowUpB1OrderToolTests
{
    private const string OtherUserId = "user-2";

    private static readonly DateTime _now = new(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc);

    private readonly InMemoryOrderStore _orders = new();
    private readonly List<OrderReturn> _returns = [];
    private readonly Mock<IOrderOperationsService> _operations = new();
    private readonly Mock<IOrderService> _orderService = new();
    private readonly Mock<IPaymentAttemptLimiter> _limiter = new();
    private readonly Mock<ICommerceEmailSender> _guestEmails = new();
    private readonly Mock<IEmailService> _email = new();
    private readonly List<MailMessage> _sent = [];
    private readonly EphemeralDataProtectionProvider _protection = new();
    private readonly OrderSettings _orderSettings = new() { SendRecoveryEmails = false, RecoveryDelayHours = 1, AllowQuoteRequests = true };
    private readonly ReturnSettings _returnSettings = new() { WindowDays = 30 };

    public CommerceFollowUpB1OrderToolTests()
    {
        _orderService.Setup(service => service.AddNoteAsync(It.IsAny<Order>(), It.IsAny<string>(), It.IsAny<OrderNoteKind>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _orderService.Setup(service => service.CancelAsync(It.IsAny<Order>(), It.IsAny<OrderCancelReason>(), It.IsAny<CancellationToken>()))
            .Callback((Order order, OrderCancelReason reason, CancellationToken _) =>
            {
                order.Status = OrderStatus.Canceled;
                order.CancelReason = reason;
            })
            .ReturnsAsync(true);
        _limiter.Setup(limiter => limiter.AcquireAsync(It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync(true);
        _guestEmails.SetupGet(sender => sender.CanSend).Returns(true);
        _guestEmails.Setup(sender => sender.SendAsync(It.IsAny<CommerceEmail>(), It.IsAny<Func<CancellationToken, Task<CommerceEmailContent>>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _email.Setup(email => email.SendAsync(It.IsAny<MailMessage>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback<MailMessage, string, CancellationToken>((message, _, _) => _sent.Add(message))
            .ReturnsAsync(Result.Success());
    }

    public static TheoryData<string> SelfServiceTools => new()
    {
        ListMyOrdersTool.TheName,
        GetMyOrderTool.TheName,
        RequestMyOrderReturnTool.TheName,
        WithdrawMyOrderReturnTool.TheName,
        DeclineMyQuoteTool.TheName,
        RequestQuoteTool.TheName,
    };

    public static TheoryData<string> StaffTools => new()
    {
        GetSalesSummaryTool.TheName,
        SendCheckoutRecoveryEmailTool.TheName,
    };

    [Theory]
    [MemberData(nameof(SelfServiceTools))]
    [MemberData(nameof(StaffTools))]
    public async Task Tool_RefusesACallerWhoIsNotSignedIn(string toolName)
    {
        // Act
        var result = await InvokeAsync(toolName, Build(signedIn: false), Arguments(toolName));

        // Assert
        Assert.Equal(OrdersAIToolBase.NotAllowedMessage, result);
        Assert.Empty(_orderService.Invocations);
    }

    [Theory]
    [MemberData(nameof(SelfServiceTools))]
    public async Task SelfServiceTool_NeedsViewOwnOrders(string toolName)
    {
        // Arrange
        var services = Build(authorize: (asked, _) => asked.Name != OrderPermissions.ViewOwnOrders.Name);

        // Act
        var result = await InvokeAsync(toolName, services, Arguments(toolName));

        // Assert
        Assert.Equal(OrdersAIToolBase.NotAllowedMessage, result);
        Assert.Equal(OrderPermissions.ViewOwnOrders.Name, Assert.Single(services.GetRequiredService<FakeAuthorizationService>().Checks).Permission);
    }

    [Theory]
    [MemberData(nameof(StaffTools))]
    public async Task StaffTool_NeedsManageOrders(string toolName)
    {
        // Arrange
        var services = Build(authorize: (asked, _) => asked.Name != OrderPermissions.ManageOrders.Name);

        // Act
        var result = await InvokeAsync(toolName, services, Arguments(toolName));

        // Assert
        Assert.Equal(OrdersAIToolBase.NotAllowedMessage, result);
        Assert.Equal(OrderPermissions.ManageOrders.Name, Assert.Single(services.GetRequiredService<FakeAuthorizationService>().Checks).Permission);
    }

    [Fact]
    public async Task GetSalesSummary_SumsEachCurrencyApart_ForThePaidDaysOfTheChannel()
    {
        // Arrange
        Paid("o-1", "USD", 100m, new DateTime(2026, 11, 2, 10, 0, 0, DateTimeKind.Utc), refunded: 10m);
        Paid("o-2", "USD", 50m, new DateTime(2026, 11, 3, 10, 0, 0, DateTimeKind.Utc));
        Paid("o-3", "EUR", 70m, new DateTime(2026, 11, 3, 11, 0, 0, DateTimeKind.Utc));
        Paid("o-4", "USD", 999m, new DateTime(2026, 11, 3, 12, 0, 0, DateTimeKind.Utc), channel: OrderChannels.PointOfSale);
        Paid("o-5", "USD", 500m, new DateTime(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc));

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(GetSalesSummaryTool.TheName, Build(), new()
        {
            ["from"] = "2026-11-01",
            ["to"] = "2026-11-03",
            ["channel"] = "online",
            ["breakdown"] = "day",
        }));
        var wrongOrder = await InvokeAsync(GetSalesSummaryTool.TheName, Build(), new() { ["from"] = "2026-11-05", ["to"] = "2026-11-01" });
        var tooLong = await InvokeAsync(GetSalesSummaryTool.TheName, Build(), new() { ["from"] = "2020-01-01", ["to"] = "2026-11-01" });

        // Assert
        var currencies = json.GetProperty("currencies").EnumerateArray().ToArray();
        var usd = currencies.Single(currency => currency.GetProperty("currency").GetString() == "USD");
        var eur = currencies.Single(currency => currency.GetProperty("currency").GetString() == "EUR");

        Assert.Equal(2, currencies.Length);
        Assert.Equal(2, usd.GetProperty("orders").GetInt32());
        Assert.Equal(150m, usd.GetProperty("totalCharged").GetDecimal());
        Assert.Equal(10m, usd.GetProperty("refunded").GetDecimal());
        Assert.Equal(140m, usd.GetProperty("net").GetDecimal());
        Assert.Equal(2, usd.GetProperty("periods").GetArrayLength());
        Assert.Equal("2026-11-02", usd.GetProperty("periods")[0].GetProperty("period").GetString());
        Assert.Equal(70m, eur.GetProperty("totalCharged").GetDecimal());
        Assert.Equal("online", json.GetProperty("channel").GetString());
        Assert.StartsWith("Nothing was summed: from must be on or before to.", wrongOrder, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was summed: a period is at most", tooLong, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SendCheckoutRecoveryEmail_SendsOnce_ThroughTheRecoveryService()
    {
        // Arrange
        var order = LeftOrder();

        // Act
        var first = await InvokeAsync(SendCheckoutRecoveryEmailTool.TheName, Build(), new() { ["orderNumber"] = order.OrderNumber });
        var second = await InvokeAsync(SendCheckoutRecoveryEmailTool.TheName, Build(), new() { ["orderId"] = order.ItemId });

        // Assert
        var json = AgentToolTestContext.ReadJson(first);
        var message = Assert.Single(_sent);

        Assert.Equal(order.ItemId, json.GetProperty("orderId").GetString());
        Assert.Equal("jordan@example.com", message.To);
        Assert.Contains("https://store.test/orders/resume/", message.TextBody, StringComparison.Ordinal);
        Assert.Equal(_now, order.RecoveryEmailSentUtc);
        Assert.StartsWith("Nothing was sent: order R-LEFT already had its recovery email", second, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SendCheckoutRecoveryEmail_RefusesAPaidOrder_AndABuyerWhoPaidSince()
    {
        // Arrange
        var paid = Paid("o-paid", "USD", 20m, _now.AddDays(-1));
        var left = LeftOrder();
        Paid("o-later", "USD", 20m, _now.AddHours(-1)).CreatedUtc = _now.AddHours(-2);

        // Act
        var paidResult = await InvokeAsync(SendCheckoutRecoveryEmailTool.TheName, Build(), new() { ["orderId"] = paid.ItemId });
        var paidSince = await InvokeAsync(SendCheckoutRecoveryEmailTool.TheName, Build(), new() { ["orderId"] = left.ItemId });

        // Assert
        Assert.StartsWith("Nothing was sent: order R-o-paid is paid", paidResult, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was sent: the buyer of order R-LEFT has paid for an order since.", paidSince, StringComparison.Ordinal);
        Assert.Empty(_sent);
        Assert.Null(left.RecoveryEmailSentUtc);
    }

    [Fact]
    public async Task ListMyOrders_ListsOnlyTheCallersOrders_WithTheOpenQuotesApart()
    {
        // Arrange
        Own(Paid("mine", "USD", 20m, _now.AddDays(-1)));
        Paid("theirs", "USD", 30m, _now.AddDays(-1)).UserId = OtherUserId;
        Own(Quote("quote-1", OrderQuoteStatus.Sent));
        Own(new Order { ItemId = "hidden-draft", OrderNumber = "R-HIDDEN", Status = OrderStatus.Draft, Currency = "USD", CreatedUtc = _now });

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(ListMyOrdersTool.TheName, Build(), []));

        // Assert
        Assert.Equal("mine", Assert.Single(json.GetProperty("orders").EnumerateArray()).GetProperty("orderId").GetString());
        var open = Assert.Single(json.GetProperty("open").EnumerateArray());
        Assert.Equal("quote-1", open.GetProperty("orderId").GetString());
        Assert.Equal("quote", open.GetProperty("kind").GetString());
        Assert.Equal(1, json.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task GetMyOrder_ShowsTheCallersOrder_AndWhatCanBeReturned_ButNotSomeoneElses()
    {
        // Arrange
        var mine = Own(Paid("mine", "USD", 40m, _now.AddDays(-2)));
        mine.CustomerPhone = "+15550001111";
        mine.CheckoutSessionId = "session-secret";
        var theirs = Paid("theirs", "USD", 30m, _now.AddDays(-1));
        theirs.UserId = OtherUserId;

        // Act
        var result = await InvokeAsync(GetMyOrderTool.TheName, Build(), new() { ["orderNumber"] = mine.OrderNumber });
        var other = await InvokeAsync(GetMyOrderTool.TheName, Build(), new() { ["orderId"] = theirs.ItemId });
        var missing = await InvokeAsync(GetMyOrderTool.TheName, Build(), new() { ["orderId"] = "nope" });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);
        var returnable = Assert.Single(json.GetProperty("returns").GetProperty("returnable").EnumerateArray());

        Assert.Equal("mine", json.GetProperty("orderId").GetString());
        Assert.Equal("line-1", returnable.GetProperty("lineId").GetString());
        Assert.Equal(2, returnable.GetProperty("quantity").GetInt32());
        Assert.DoesNotContain("+1555", result, StringComparison.Ordinal);
        Assert.DoesNotContain("session-secret", result, StringComparison.Ordinal);
        Assert.Equal("Nothing was found: you have no order with the id 'theirs'. Use listMyOrders to find it.", other);
        Assert.Equal("Nothing was found: you have no order with the id 'nope'. Use listMyOrders to find it.", missing);
    }

    [Fact]
    public async Task RequestMyOrderReturn_RecordsTheRequest_ForTheCallersPaidOrderOnly()
    {
        // Arrange
        var mine = Own(Paid("mine", "USD", 40m, _now.AddDays(-2)));
        var theirs = Paid("theirs", "USD", 30m, _now.AddDays(-1));
        theirs.UserId = OtherUserId;

        // Act
        var badReason = await InvokeAsync(RequestMyOrderReturnTool.TheName, Build(), ReturnArguments(mine.ItemId, "Because"));
        var result = await InvokeAsync(RequestMyOrderReturnTool.TheName, Build(), ReturnArguments(mine.ItemId, "Doesn't fit"));
        var other = await InvokeAsync(RequestMyOrderReturnTool.TheName, Build(), ReturnArguments(theirs.ItemId, "Doesn't fit"));

        // Assert
        var json = AgentToolTestContext.ReadJson(result);
        var orderReturn = Assert.Single(_returns);

        Assert.StartsWith("Nothing was requested: Choose why you're returning", badReason, StringComparison.Ordinal);
        Assert.Equal(orderReturn.ItemId, json.GetProperty("returnId").GetString());
        Assert.Equal("mine", orderReturn.OrderId);
        Assert.Equal(1, orderReturn.Quantity);
        Assert.Equal(OrderReturnStatus.Requested, orderReturn.Status);
        Assert.StartsWith("Nothing was requested: you have no order with the id 'theirs'.", other, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithdrawMyOrderReturn_WithdrawsTheCallersOpenRequest_ButNotSomeoneElses()
    {
        // Arrange
        Own(Paid("mine", "USD", 40m, _now.AddDays(-2)));
        Paid("theirs", "USD", 30m, _now.AddDays(-1)).UserId = OtherUserId;
        var mine = Return("ret-1", "mine", OrderReturnStatus.Requested);
        var answered = Return("ret-2", "mine", OrderReturnStatus.Approved);
        var theirs = Return("ret-3", "theirs", OrderReturnStatus.Requested);

        // Act
        var result = await InvokeAsync(WithdrawMyOrderReturnTool.TheName, Build(), new() { ["returnId"] = "ret-1" });
        var refused = await InvokeAsync(WithdrawMyOrderReturnTool.TheName, Build(), new() { ["returnId"] = "ret-2" });
        var other = await InvokeAsync(WithdrawMyOrderReturnTool.TheName, Build(), new() { ["returnId"] = "ret-3" });

        // Assert
        Assert.Equal("ret-1", AgentToolTestContext.ReadJson(result).GetProperty("returnId").GetString());
        Assert.Equal(OrderReturnStatus.Canceled, mine.Status);
        Assert.StartsWith("Nothing was withdrawn: return RMA-ret-2 is approved", refused, StringComparison.Ordinal);
        Assert.Equal(OrderReturnStatus.Approved, answered.Status);
        Assert.Equal("Nothing was withdrawn: you have no return with the id 'ret-3'. Use getMyOrder to find it.", other);
        Assert.Equal(OrderReturnStatus.Requested, theirs.Status);
    }

    [Fact]
    public async Task DeclineMyQuote_CancelsTheCallersQuote_ButNotSomeoneElses()
    {
        // Arrange
        var mine = Own(Quote("quote-1", OrderQuoteStatus.Sent));
        var theirs = Quote("quote-2", OrderQuoteStatus.Sent);
        theirs.UserId = OtherUserId;

        // Act
        var result = await InvokeAsync(DeclineMyQuoteTool.TheName, Build(), new() { ["orderId"] = "quote-1" });
        var again = await InvokeAsync(DeclineMyQuoteTool.TheName, Build(), new() { ["orderId"] = "quote-1" });
        var other = await InvokeAsync(DeclineMyQuoteTool.TheName, Build(), new() { ["orderId"] = "quote-2" });

        // Assert
        Assert.Equal("quote-1", AgentToolTestContext.ReadJson(result).GetProperty("orderId").GetString());
        Assert.Equal(OrderQuoteStatus.Declined, mine.Quote.Status);
        Assert.Equal(OrderStatus.Canceled, mine.Status);
        Assert.StartsWith("Nothing was declined: quote R-quote-1 is declined", again, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was declined: you have no order with the id 'quote-2'.", other, StringComparison.Ordinal);
        Assert.Equal(OrderQuoteStatus.Sent, theirs.Quote.Status);
    }

    [Fact]
    public async Task RequestQuote_IsRefused_WhenTheStoreTakesNoRequests_OrTheSessionIsAnotherUsers()
    {
        // Arrange
        var someoneElse = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, OtherUserId), new Claim(ClaimTypes.Name, "other")], "Test"));

        // Act
        var otherSession = await InvokeAsync(RequestQuoteTool.TheName, Build(user: someoneElse), new() { ["message"] = "100 mugs" });
        _orderSettings.AllowQuoteRequests = false;
        var closed = await InvokeAsync(RequestQuoteTool.TheName, Build(), new() { ["message"] = "100 mugs" });

        // Assert
        Assert.StartsWith("Nothing was requested: your cart can only be read in your own signed-in session", otherSession, StringComparison.Ordinal);
        Assert.Equal("Nothing was requested: this store doesn't take quote requests.", closed);
        Assert.Empty(_orders.Orders);
    }

    [Fact]
    public async Task FindStoreOrder_ForAGuest_ReturnsTheStatusOnly_AndNeverThePageLink()
    {
        // Arrange
        var order = Paid("o-1", "USD", 20m, _now.AddDays(-1));
        order.OrderNumber = "R-1001";
        order.CustomerEmail = "guest@example.com";
        order.CustomerName = "Guest Buyer";
        order.FulfillmentStatus = OrderFulfillmentStatus.PartiallyFulfilled;
        var services = Build(signedIn: false);

        // Act
        var result = await InvokeAsync(FindStoreOrderTool.TheName, services, new() { ["orderNumber"] = "#r-1001", ["email"] = "GUEST@example.com " });
        var wrongEmail = await InvokeAsync(FindStoreOrderTool.TheName, services, new() { ["orderNumber"] = "R-1001", ["email"] = "other@example.com" });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.Equal("R-1001", json.GetProperty("number").GetString());
        Assert.Equal("paid", json.GetProperty("status").GetString());
        Assert.Equal("partlyShipped", json.GetProperty("shipping").GetString());
        Assert.DoesNotContain("orders/view", result, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Guest Buyer", result, StringComparison.Ordinal);
        Assert.DoesNotContain("guest@example.com", result, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(FindStoreOrderTool.NotFoundMessage, wrongEmail);
        _limiter.Verify(limiter => limiter.AcquireAsync(GuestOrderLookupService.TrackScope, It.IsAny<string>()), Times.Exactly(2));
    }

    [Fact]
    public async Task FindStoreOrder_AnswersNotFound_WhenTheGuessesRanOut()
    {
        // Arrange
        var order = Paid("o-1", "USD", 20m, _now.AddDays(-1));
        order.OrderNumber = "R-1001";
        order.CustomerEmail = "guest@example.com";
        _limiter.Setup(limiter => limiter.AcquireAsync(GuestOrderLookupService.TrackScope, It.IsAny<string>())).ReturnsAsync(false);

        // Act
        var result = await InvokeAsync(FindStoreOrderTool.TheName, Build(signedIn: false), new() { ["orderNumber"] = "R-1001", ["email"] = "guest@example.com" });

        // Assert
        Assert.Equal(FindStoreOrderTool.NotFoundMessage, result);
    }

    [Fact]
    public async Task EmailStoreOrderLinks_AnswersTheSame_WhetherOrNotTheEmailHasOrders()
    {
        // Arrange
        Paid("o-1", "USD", 20m, _now.AddDays(-1)).CustomerEmail = "guest@example.com";
        var services = Build(signedIn: false);

        // Act
        var withOrders = await InvokeAsync(EmailStoreOrderLinksTool.TheName, services, new() { ["email"] = "guest@example.com" });
        var withoutOrders = await InvokeAsync(EmailStoreOrderLinksTool.TheName, services, new() { ["email"] = "nobody@example.com" });
        var notAnEmail = await InvokeAsync(EmailStoreOrderLinksTool.TheName, services, new() { ["email"] = "not an email" });

        // Assert
        Assert.Equal(EmailStoreOrderLinksTool.SentMessage, withOrders);
        Assert.Equal(withOrders, withoutOrders);
        Assert.StartsWith("Nothing was sent:", notAnEmail, StringComparison.Ordinal);
        Assert.DoesNotContain("orders/view", withOrders, StringComparison.OrdinalIgnoreCase);
        _guestEmails.Verify(sender => sender.SendAsync(It.Is<CommerceEmail>(email => email.To == "guest@example.com"), It.IsAny<Func<CancellationToken, Task<CommerceEmailContent>>>(), It.IsAny<CancellationToken>()), Times.Once);
        _guestEmails.Verify(sender => sender.SendAsync(It.Is<CommerceEmail>(email => email.To == "nobody@example.com"), It.IsAny<Func<CancellationToken, Task<CommerceEmailContent>>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private static Dictionary<string, object> ReturnArguments(string orderId, string reason)
        => new()
        {
            ["orderId"] = orderId,
            ["lines"] = new[] { new Dictionary<string, object> { ["lineId"] = "line-1", ["quantity"] = 1, ["reason"] = reason } },
            ["comment"] = "Too small.",
        };

    private static Dictionary<string, object> Arguments(string toolName)
        => toolName switch
        {
            ListMyOrdersTool.TheName or GetSalesSummaryTool.TheName or RequestQuoteTool.TheName => [],
            WithdrawMyOrderReturnTool.TheName => new() { ["returnId"] = "ret-1" },
            RequestMyOrderReturnTool.TheName => ReturnArguments("mine", "Doesn't fit"),
            _ => new() { ["orderId"] = "mine" },
        };

    private Order Paid(string id, string currency, decimal total, DateTime paidUtc, decimal refunded = 0m, string channel = null)
    {
        var order = new Order
        {
            ItemId = id,
            OrderNumber = "R-" + id,
            Status = OrderStatus.Paid,
            Currency = currency,
            Subtotal = total,
            Total = total,
            Refunds = refunded > 0m ? [new OrderRefund { RefundId = "refund-" + id, Amount = refunded, Currency = currency, CreatedUtc = paidUtc.AddDays(1) }] : [],
            Channel = channel,
            CreatedUtc = paidUtc.AddMinutes(-5),
            PaidUtc = paidUtc,
            CustomerEmail = "jordan@example.com",
            Lines = [new OrderLine { LineId = "line-1", ContentItemId = "mug", Title = "Classic mug", Quantity = 2, UnitPrice = total / 2, LineTotal = total }],
        };

        _orders.Orders.Add(order);

        return order;
    }

    private Order Quote(string id, OrderQuoteStatus status)
    {
        var order = new Order
        {
            ItemId = id,
            OrderNumber = "R-" + id,
            Status = OrderStatus.Draft,
            Currency = "USD",
            Subtotal = 90m,
            Total = 90m,
            CreatedUtc = _now.AddDays(-1),
            Quote = new OrderQuote { Status = status, RequestedUtc = _now.AddDays(-1), SentUtc = _now.AddHours(-3) },
            Lines = [new OrderLine { LineId = "line-1", ContentItemId = "mug", Title = "Classic mug", Quantity = 9, UnitPrice = 10m, LineTotal = 90m }],
        };

        _orders.Orders.Add(order);

        return order;
    }

    private static Order Own(Order order)
    {
        order.UserId = AgentToolTestContext.UserId;

        return order;
    }

    private Order LeftOrder()
    {
        var order = new Order
        {
            ItemId = "left-1",
            OrderNumber = "R-LEFT",
            Currency = "USD",
            Status = OrderStatus.Canceled,
            CancelReason = OrderCancelReason.CheckoutExpired,
            CanceledUtc = _now.AddMinutes(-10),
            CreatedUtc = _now.AddHours(-3),
            ModifiedUtc = _now.AddMinutes(-10),
            CustomerEmail = "jordan@example.com",
            CustomerName = "Jordan",
            Lines = [new OrderLine { Title = "Contoso Cap", Quantity = 2, UnitPrice = 25m, LineTotal = 50m }],
        };

        _orders.Orders.Add(order);

        return order;
    }

    private OrderReturn Return(string id, string orderId, OrderReturnStatus status)
    {
        var orderReturn = new OrderReturn
        {
            ItemId = id,
            Number = "RMA-" + id,
            OrderId = orderId,
            UserId = AgentToolTestContext.UserId,
            Currency = "USD",
            Status = status,
            Lines = [new OrderReturnLine { LineId = "line-1", Title = "Classic mug", Quantity = 1, Reason = "Doesn't fit" }],
        };

        _returns.Add(orderReturn);

        return orderReturn;
    }

    private ServiceProvider Build(bool signedIn = true, Func<Permission, object, bool> authorize = null, ClaimsPrincipal user = null)
    {
        var services = AgentToolTestContext.CreateServices(signedIn, authorize);
        var clock = Mock.Of<IClock>(item => item.UtcNow == _now);

        // The chat publishes the caller through IUserAccessor; the request's session can be someone else's.
        if (user is not null)
        {
            services.AddSingleton(Mock.Of<IUserAccessor>(accessor => accessor.User == user));
        }

        var site = new Mock<ISite>();
        site.Setup(item => item.GetOrCreate<OrderSettings>()).Returns(() => _orderSettings);
        site.Setup(item => item.GetOrCreate<ReturnSettings>()).Returns(() => _returnSettings);
        site.SetupGet(item => item.BaseUrl).Returns("https://store.test/");
        site.SetupGet(item => item.SiteName).Returns("Contoso");
        var siteService = new Mock<ISiteService>();
        siteService.Setup(item => item.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        var returnStore = new Mock<IOrderReturnStore>();
        returnStore.Setup(store => store.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, CancellationToken _) => _returns.FirstOrDefault(entry => entry.ItemId == id));
        returnStore.Setup(store => store.ListByOrderAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string orderId, CancellationToken _) => (IReadOnlyList<OrderReturn>)[.. _returns.Where(entry => entry.OrderId == orderId)]);
        returnStore.Setup(store => store.CreateAsync(It.IsAny<OrderReturn>(), It.IsAny<CancellationToken>()))
            .Callback((OrderReturn orderReturn, CancellationToken _) => _returns.Add(orderReturn))
            .Returns(ValueTask.CompletedTask);

        var numbers = new Mock<INumberSequence>();
        numbers.Setup(sequence => sequence.NextAsync(It.IsAny<string>(), It.IsAny<NumberSequenceOptions>(), It.IsAny<CancellationToken>())).ReturnsAsync(7L);

        services.AddSingleton(clock);
        services.AddSingleton<IOrderStore>(_orders);
        services.AddSingleton(_operations.Object);
        services.AddSingleton(_orderService.Object);
        services.AddSingleton(siteService.Object);
        services.AddSingleton(returnStore.Object);
        services.AddSingleton(Mock.Of<YesSqlSession>());
        services.AddSingleton<OrdersToolScope>();
        services.AddSingleton(sp => new AccountOrderService(_orders, _operations.Object, sp.GetRequiredService<Microsoft.AspNetCore.Authorization.IAuthorizationService>()));
        services.AddSingleton(sp => new OrderPayLinks(sp, clock));
        services.AddSingleton(new OrderReturnService(
            returnStore.Object,
            _orders,
            _orderService.Object,
            [],
            null,
            new OrderReturnEmailSender(Mock.Of<ICommerceEmailSender>(), _orders, Mock.Of<IOrderLinkService>(), siteService.Object, System.Text.Encodings.Web.HtmlEncoder.Default, new PassThroughStringLocalizer<OrderReturnEmailSender>()),
            numbers.Object,
            siteService.Object,
            clock,
            new PassThroughStringLocalizer<OrderReturnService>()));
        services.AddSingleton(new QuoteService(null, _orderService.Object, _orders, null, siteService.Object, null, null, clock, new PassThroughStringLocalizer<QuoteService>()));
        services.AddSingleton(sp => new GuestOrderLookupService(
            _orders,
            Mock.Of<IOrderLinkService>(links => links.CreateUrlAsync(It.IsAny<Order>()) == Task.FromResult("https://store.test/orders/view/secret-token")),
            new OrderLinksEmailBuilder(sp.GetRequiredService<ILocalClock>(), new PassThroughStringLocalizer<OrderLinksEmailBuilder>()),
            _limiter.Object,
            _guestEmails.Object,
            clock));
        services.AddSingleton(sp => new CheckoutRecoveryService(
            _orders,
            Mock.Of<ICheckoutSessionStore>(),
            new CheckoutRecoveryLinks(SignedLinkDoubles.Tokens(_protection), SignedLinkDoubles.Urls(siteService.Object, new ResumeLinkGenerator())),
            siteService.Object,
            CommerceEmailSenders.Create(_email.Object),
            clock,
            NullLogger<CheckoutRecoveryService>.Instance,
            new PassThroughStringLocalizer<CheckoutRecoveryService>()));
        services.AddSingleton(sp => new OrderReportReader(_orders));

        return services.BuildServiceProvider();
    }

    private static Task<string> InvokeAsync(string toolName, IServiceProvider services, Dictionary<string, object> arguments)
    {
        AIFunction tool = toolName switch
        {
            GetSalesSummaryTool.TheName => new GetSalesSummaryTool(),
            SendCheckoutRecoveryEmailTool.TheName => new SendCheckoutRecoveryEmailTool(),
            ListMyOrdersTool.TheName => new ListMyOrdersTool(),
            GetMyOrderTool.TheName => new GetMyOrderTool(),
            RequestMyOrderReturnTool.TheName => new RequestMyOrderReturnTool(),
            WithdrawMyOrderReturnTool.TheName => new WithdrawMyOrderReturnTool(),
            DeclineMyQuoteTool.TheName => new DeclineMyQuoteTool(),
            RequestQuoteTool.TheName => new RequestQuoteTool(),
            FindStoreOrderTool.TheName => new FindStoreOrderTool(),
            _ => new EmailStoreOrderLinksTool(),
        };

        return AgentToolTestContext.InvokeAsync(tool, services, arguments);
    }

    // Builds the resume path the way the route does: orders/resume/{token}.
    private sealed class ResumeLinkGenerator : LinkGenerator
    {
        public override string GetPathByAddress<TAddress>(HttpContext httpContext, TAddress address, RouteValueDictionary values, RouteValueDictionary ambientValues = null, PathString? pathBase = null, FragmentString fragment = default, LinkOptions options = null)
            => Path(values);

        public override string GetPathByAddress<TAddress>(TAddress address, RouteValueDictionary values, PathString pathBase = default, FragmentString fragment = default, LinkOptions options = null)
            => Path(values);

        public override string GetUriByAddress<TAddress>(HttpContext httpContext, TAddress address, RouteValueDictionary values, RouteValueDictionary ambientValues = null, string scheme = null, HostString? host = null, PathString? pathBase = null, FragmentString fragment = default, LinkOptions options = null)
            => throw new NotSupportedException();

        public override string GetUriByAddress<TAddress>(TAddress address, RouteValueDictionary values, string scheme, HostString host, PathString pathBase = default, FragmentString fragment = default, LinkOptions options = null)
            => throw new NotSupportedException();

        private static string Path(RouteValueDictionary values)
            => "/orders/resume/" + Uri.EscapeDataString(values["token"]?.ToString() ?? string.Empty);
    }
}
