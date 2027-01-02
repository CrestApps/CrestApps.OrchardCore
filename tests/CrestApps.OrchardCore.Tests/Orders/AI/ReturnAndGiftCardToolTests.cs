using CrestApps.OrchardCore.Orders.AI;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Agent.Indexing;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;
using YesSqlSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Orders.AI;

/// <summary>
/// The return, gift card and order diagnosis tools check no permission (whoever may chat with the AI profile may use
/// them, anonymous callers included), list returns with the Returns page's filters, never return a gift card's code, guard money with an amount, the card's
/// currency and an idempotency key, and refuse a return's refund through <c>refundOrder</c> when returns are off.
/// </summary>
public sealed class ReturnAndGiftCardToolTests
{
    private readonly GiftCard _card = new()
    {
        ItemId = "card-1",
        Code = "ABCD-EFGH-IJKL-7Q2K",
        InitialValue = 50m,
        Balance = 30m,
        Currency = "USD",
        RecipientEmail = "maria@example.com",
        Activity = [new GiftCardActivity { Amount = 50m, Balance = 50m, Reason = "Issued", CreatedUtc = new DateTime(2026, 11, 1, 9, 0, 0, DateTimeKind.Utc) }],
    };

    private readonly Order _order = new()
    {
        ItemId = "order-1",
        OrderNumber = "1042",
        Status = OrderStatus.Paid,
        Currency = "USD",
        Total = 55m,
    };

    private readonly Mock<IOrderReturnStore> _returns = new();
    private readonly Mock<IGiftCardStore> _cards = new();
    private readonly Mock<IOrderStore> _orders = new();
    private readonly Mock<IOrderOperationsService> _operations = new();
    private OrderReturnQuery _returnQuery;

    public ReturnAndGiftCardToolTests()
    {
        _returns.Setup(store => store.PageAsync(It.IsAny<OrderReturnQuery>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .Callback((OrderReturnQuery query, int _, int _, CancellationToken _) => _returnQuery = query)
            .ReturnsAsync((0, (IReadOnlyList<OrderReturn>)[]));
        _cards.Setup(store => store.FindByIdAsync("card-1", It.IsAny<CancellationToken>())).ReturnsAsync(_card);
        _orders.Setup(store => store.FindByIdAsync("order-1", It.IsAny<CancellationToken>())).ReturnsAsync(_order);
        _operations.Setup(operations => operations.GetMoneyAsync(_order, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OrderMoney { Currency = "USD", Refundable = 55m });
    }

    [Theory]
    [InlineData(AdjustGiftCardBalanceTool.TheName, 20, "USD", false, "Add $20.00 USD to the gift card that ends in 7Q2K. It then holds $50.00 USD.")]
    [InlineData(AdjustGiftCardBalanceTool.TheName, -10, "usd", false, "Take $10.00 USD off the gift card that ends in 7Q2K. It then holds $20.00 USD.")]
    [InlineData(AdjustGiftCardBalanceTool.TheName, -31, "USD", false, "This will be refused: the gift card that ends in 7Q2K holds $30.00 USD, and the amount given does not fit that.")]
    [InlineData(IssueGiftCardTool.TheName, 25, "usd", true, "Issue a gift card of $25.00 USD and e-mail its code to maria@example.com. Whoever has the code can pay with it.")]
    [InlineData(IssueGiftCardTool.TheName, 25, "USD", false, "Issue a gift card of $25.00 USD. Its code is not e-mailed.")]
    [InlineData(IssueGiftCardTool.TheName, -25, "USD", false, null)]
    public async Task TheApprovalCardOfAGiftCard_SaysWhatItIsWorth_AndNeverItsCode(string tool, double amount, string currency, bool sendEmail, string expected)
    {
        // Act
        var said = await AgentToolTestContext.InvokeAsync(new ToolCallSentence<GiftCardCallDescriber>(tool), Build(), new() { ["giftCardId"] = "card-1", ["amount"] = (decimal)amount, ["currency"] = currency, ["sendEmail"] = sendEmail, ["recipientEmail"] = "maria@example.com" });

        // Assert
        Assert.Equal(expected, said);
    }

    [Fact]
    public async Task TheApprovalCardOfAGiftCardEmail_SaysWhoGetsTheCode_AndNeverTheCode()
    {
        // Act
        var said = await AgentToolTestContext.InvokeAsync(new ToolCallSentence<GiftCardCallDescriber>(EmailGiftCardTool.TheName), Build(), new() { ["giftCardId"] = "card-1" });
        _card.RecipientEmail = null;
        var withoutAddress = await AgentToolTestContext.InvokeAsync(new ToolCallSentence<GiftCardCallDescriber>(EmailGiftCardTool.TheName), Build(), new() { ["giftCardId"] = "card-1" });

        // Assert
        Assert.StartsWith("E-mail the code of the gift card that ends in ", said, StringComparison.Ordinal);
        Assert.EndsWith(" to maria@example.com. Whoever has the code can pay with it.", said, StringComparison.Ordinal);
        Assert.EndsWith("has no e-mail address to send it to.", withoutAddress, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("approve", "Approve return RMA-1 of Maria Lopez on order 1042 and e-mail the buyer how to send the items back. No money is given back yet.")]
    [InlineData("decline", "Decline return RMA-1 of Maria Lopez on order 1042 and e-mail the buyer why.")]
    [InlineData("exchanged", "Close return RMA-1 of Maria Lopez on order 1042 as exchanged and e-mail the buyer.")]
    [InlineData("lose", null)]
    public async Task TheApprovalCardOfAReturn_NamesTheReturnTheBuyerAndTheOrder(string action, string expected)
    {
        // Arrange
        UseReturn(0).CustomerName = "Maria Lopez";

        // Act
        var said = await AgentToolTestContext.InvokeAsync(new ToolCallSentence<OrderReturnCallDescriber>(UpdateOrderReturnStatusTool.TheName), Build(), new() { ["returnId"] = "return-1", ["action"] = action });

        // Assert
        Assert.Equal(expected, said);
    }

    [Fact]
    public async Task ListOrderReturns_UsesTheReturnsPagesFilters()
    {
        // Act
        var declined = AgentToolTestContext.ReadJson(await InvokeAsync(ListOrderReturnsTool.TheName, Build(), new() { ["status"] = "declined", ["search"] = "RMA-26" }));
        var declinedQuery = _returnQuery;
        await InvokeAsync(ListOrderReturnsTool.TheName, Build(), []);
        var openQuery = _returnQuery;
        var wrong = await InvokeAsync(ListOrderReturnsTool.TheName, Build(), new() { ["status"] = "lost" });

        // Assert
        Assert.Equal(OrderReturnStatus.Rejected, declinedQuery.Status);
        Assert.Equal("RMA-26", declinedQuery.Search);
        Assert.Equal(0, declined.GetProperty("total").GetInt32());
        Assert.Null(openQuery.Status);
        Assert.False(openQuery.All);
        Assert.StartsWith("Nothing was listed: status must be", wrong, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetOrderReturn_SaysWhenTheReturnIsMissing()
    {
        // Act
        var result = await InvokeAsync(GetOrderReturnTool.TheName, Build(), new() { ["returnId"] = "missing" });

        // Assert
        Assert.Equal("Nothing was done: no return has the id 'missing'. Use listOrderReturns to find it.", result);
    }

    [Theory]
    [InlineData(0, 50, true)]
    [InlineData(30, 20, false)]
    public async Task GetOrderReturn_SuggestsWhatIsLeftToRefund_AndSaysWhetherItCanStillBeDecided(int refunded, int suggested, bool canDecide)
    {
        // Arrange: a $50 return, with $55 still refundable on the order.
        UseReturn(refunded);

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(GetOrderReturnTool.TheName, Build(), new() { ["returnId"] = "return-1" }));

        // Assert
        Assert.Equal(suggested, json.GetProperty("suggestedRefund").GetDecimal());
        Assert.Equal(refunded, json.GetProperty("refundedAmount").GetDecimal());
        Assert.Equal(canDecide, json.GetProperty("canDecide").GetBoolean());
    }

    [Fact]
    public async Task UpdateOrderReturnStatus_RefusesToDeclineAPartlyRefundedReturn()
    {
        // Arrange
        var orderReturn = UseReturn(refunded: 30);

        // Act
        var result = await InvokeAsync(UpdateOrderReturnStatusTool.TheName, Build(returnsOn: true), new() { ["returnId"] = "return-1", ["action"] = "decline", ["message"] = "Worn." });

        // Assert
        Assert.Equal("Nothing was done: 30.00 USD was already refunded for return RMA-1, so it can't be declined.", result);
        Assert.Equal(OrderReturnStatus.Approved, orderReturn.Status);
    }

    [Theory]
    [InlineData(0, "The refund closes the return and emails the buyer.")]
    [InlineData(15, "The return stays open for the part that would not be refunded, and the buyer isn't emailed.")]
    public async Task PreviewRefund_OfAReturn_SaysItClosesOnlyWhenEverythingWouldGoBack(int notCovered, string expected)
    {
        // Arrange
        UseReturn(refunded: 0);
        var plan = new OrderRefundPlan { NotCovered = notCovered };

        if (notCovered > 0)
        {
            plan.Skipped.Add(new OrderRefundPortion(OrderRefundPortionKind.Transaction, "Order 1042", 40m, null, null));
            plan.StopReason = "Nothing paid online for this transaction can be refunded.";
        }

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(PreviewRefundTool.TheName, Build(returnsOn: true, planner: new FixedRefundPlanner(plan)), new()
        {
            ["orderId"] = "order-1",
            ["amount"] = 50m,
            ["currency"] = "USD",
            ["returnId"] = "return-1",
        }));

        // Assert
        var notes = json.GetProperty("notes").EnumerateArray().Select(note => note.GetString()).ToList();

        Assert.Equal(expected, notes[^1]);
        Assert.Equal(
            notCovered > 0,
            notes.Contains("The refund stops at the skipped payment: Nothing paid online for this transaction can be refunded. Nothing goes to another payment, a gift card or store credit instead."));
    }

    [Fact]
    public async Task GetGiftCard_NeverReturnsTheCode()
    {
        // Act
        var result = await InvokeAsync(GetGiftCardTool.TheName, Build(), new() { ["giftCardId"] = "card-1" });
        var json = AgentToolTestContext.ReadJson(result);

        // Assert
        Assert.Equal("7Q2K", json.GetProperty("codeEndsWith").GetString());
        Assert.Equal(30m, json.GetProperty("balance").GetDecimal());
        Assert.DoesNotContain("ABCD", result, StringComparison.Ordinal);
        Assert.DoesNotContain("EFGH", result, StringComparison.Ordinal);
        Assert.Single(json.GetProperty("activity").EnumerateArray());
    }

    [Fact]
    public async Task IssueGiftCard_NeedsAKey_AndAnAmountTheCurrencyAllows()
    {
        // Act
        var noKey = await InvokeAsync(IssueGiftCardTool.TheName, Build(), new() { ["amount"] = 50m, ["currency"] = "USD" });
        var tooPrecise = await InvokeAsync(IssueGiftCardTool.TheName, Build(), new() { ["amount"] = 50.125m, ["currency"] = "USD", ["idempotencyKey"] = "card-maria" });
        var noValue = await InvokeAsync(IssueGiftCardTool.TheName, Build(), new() { ["amount"] = 0m, ["currency"] = "USD", ["idempotencyKey"] = "card-maria" });
        var code = await InvokeAsync(IssueGiftCardTool.TheName, Build(), new() { ["amount"] = 50m, ["currency"] = "USD", ["idempotencyKey"] = "card-maria", ["code"] = "MYOWNCODE1" });

        // Assert
        Assert.StartsWith("Nothing was issued: give a new idempotencyKey", noKey, StringComparison.Ordinal);
        Assert.Contains("more decimal places than USD allows", tooPrecise, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was issued:", noValue, StringComparison.Ordinal);
        Assert.Equal("Nothing was done: 'code' is not an argument of issueGiftCard. Use only the arguments the tool declares.", code);
        _cards.Verify(store => store.CreateAsync(It.IsAny<GiftCard>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AdjustGiftCardBalance_RefusesAnotherCurrency_AndMoreThanTheBalance()
    {
        // Act
        var euros = await InvokeAsync(AdjustGiftCardBalanceTool.TheName, Build(), new() { ["giftCardId"] = "card-1", ["amount"] = 10m, ["currency"] = "EUR", ["reason"] = "Apology", ["idempotencyKey"] = "adjust-1" });
        var tooMuch = await InvokeAsync(AdjustGiftCardBalanceTool.TheName, Build(), new() { ["giftCardId"] = "card-1", ["amount"] = -40m, ["currency"] = "USD", ["reason"] = "Correction", ["idempotencyKey"] = "adjust-2" });

        // Assert
        Assert.Equal("Nothing was changed: the card is in USD; give the amount in USD.", euros);
        Assert.Equal("Nothing was changed: the card's balance is only 30.00 USD.", tooMuch);
        Assert.Equal(30m, _card.Balance);
    }

    [Fact]
    public async Task UpdateGiftCard_KeepsTheCardUsable_ThroughItsLastDay()
    {
        // Act
        await InvokeAsync(UpdateGiftCardTool.TheName, Build(), new() { ["giftCardId"] = "card-1", ["expires"] = "2026-12-31" });

        // Assert
        Assert.Equal(new DateTime(2026, 12, 31, 23, 59, 59, DateTimeKind.Utc), _card.ExpiresUtc);
    }

    [Fact]
    public async Task UpdateGiftCard_LeavesTheCardUnchanged_WhenAnArgumentIsWrong()
    {
        // Act
        var result = await InvokeAsync(UpdateGiftCardTool.TheName, Build(), new() { ["giftCardId"] = "card-1", ["isEnabled"] = false, ["expires"] = "not a date" });

        // Assert
        Assert.StartsWith("Nothing was changed: expires must be", result, StringComparison.Ordinal);
        Assert.True(_card.IsEnabled);
        _cards.Verify(store => store.UpdateAsync(It.IsAny<GiftCard>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RefundOrder_WithAReturn_IsRefused_WhenReturnsAreOff()
    {
        // Act
        var result = await InvokeAsync(RefundOrderTool.TheName, Build(), new()
        {
            ["orderId"] = "order-1",
            ["amount"] = 20m,
            ["currency"] = "USD",
            ["idempotencyKey"] = "refund-return-1",
            ["returnId"] = "return-1",
        });

        // Assert
        Assert.Equal("Nothing was refunded: returns are not turned on for this site (the Returns feature). Leave out returnId.", result);
        _operations.Verify(operations => operations.RefundAsync(It.IsAny<Order>(), It.IsAny<decimal?>(), It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task DiagnoseOrder_RunsForAnAnonymousCallerHoldingNoPermission_AndSaysWhenTheLedgersAreOff()
    {
        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(DiagnoseOrderTool.TheName, Build(signedIn: false, authorize: (_, _) => false), new() { ["orderId"] = "order-1" }));

        // Assert
        Assert.False(json.GetProperty("ledger").GetProperty("available").GetBoolean());
        Assert.Equal("paid", json.GetProperty("status").GetString());
        Assert.Contains(json.GetProperty("findings").EnumerateArray(), finding => finding.GetString().Contains("nothing has shipped", StringComparison.Ordinal));
    }

    private OrderReturn UseReturn(int refunded)
    {
        var orderReturn = new OrderReturn
        {
            ItemId = "return-1",
            Number = "RMA-1",
            OrderId = "order-1",
            OrderNumber = "1042",
            Status = OrderReturnStatus.Approved,
            Currency = "USD",
            RefundedAmount = refunded,
            Lines = [new OrderReturnLine { LineId = "mug", Title = "Mug", Quantity = 2, UnitPrice = 25m }],
        };

        _returns.Setup(store => store.FindByIdAsync("return-1", It.IsAny<CancellationToken>())).ReturnsAsync(orderReturn);

        return orderReturn;
    }

    private ServiceProvider Build(bool signedIn = true, Func<Permission, object, bool> authorize = null, bool returnsOn = false, IOrderRefundPlanner planner = null)
    {
        var services = AgentToolTestContext.CreateServices(signedIn, authorize);

        if (returnsOn)
        {
            // The tools these tests run stop before the service needs anything else.
            services.AddSingleton(new OrderReturnService(_returns.Object, _orders.Object, null, [], null, null, null, null, null, null, null, null));
        }

        if (planner is not null)
        {
            services.AddSingleton(planner);
        }

        services.AddSingleton(_returns.Object);
        services.AddSingleton(_cards.Object);
        services.AddSingleton(_orders.Object);
        services.AddSingleton(_operations.Object);
        services.AddSingleton(Mock.Of<YesSqlSession>());
        services.AddSingleton<OrdersToolScope>();
        services.AddSingleton<IDistributedCache>(new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())));
        services.AddSingleton<IDistributedLock>(new FakeDistributedLock());
        services.AddSingleton(typeof(IStringLocalizer<>), typeof(PassThroughStringLocalizer<>));
        services.AddSingleton(Mock.Of<IClock>(clock => clock.UtcNow == new DateTime(2026, 11, 19, 12, 0, 0, DateTimeKind.Utc)));

        return services.BuildServiceProvider();
    }

    private static Task<string> InvokeAsync(string toolName, IServiceProvider services, Dictionary<string, object> arguments)
    {
        AIFunction tool = toolName switch
        {
            ListOrderReturnsTool.TheName => new ListOrderReturnsTool(),
            GetOrderReturnTool.TheName => new GetOrderReturnTool(),
            UpdateOrderReturnStatusTool.TheName => new UpdateOrderReturnStatusTool(),
            ReceiveOrderReturnTool.TheName => new ReceiveOrderReturnTool(),
            DiagnoseOrderTool.TheName => new DiagnoseOrderTool(),
            PreviewRefundTool.TheName => new PreviewRefundTool(),
            ListGiftCardsTool.TheName => new ListGiftCardsTool(),
            GetGiftCardTool.TheName => new GetGiftCardTool(),
            IssueGiftCardTool.TheName => new IssueGiftCardTool(),
            UpdateGiftCardTool.TheName => new UpdateGiftCardTool(),
            AdjustGiftCardBalanceTool.TheName => new AdjustGiftCardBalanceTool(),
            EmailGiftCardTool.TheName => new EmailGiftCardTool(),
            _ => new RefundOrderTool(),
        };

        return AgentToolTestContext.InvokeAsync(tool, services, arguments);
    }

    // Moq can't implement the internal interface.
    private sealed class FixedRefundPlanner(OrderRefundPlan plan) : IOrderRefundPlanner
    {
        public Task<OrderRefundPlan> PlanRefundAsync(Order order, decimal amount, bool asStoreCredit, CancellationToken cancellationToken = default)
            => Task.FromResult(plan);
    }
}
