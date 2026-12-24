using CrestApps.Core.Models;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.Tests.Customers;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Timeline;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Carts;

/// <summary>
/// What the store does to an order from its page: refunds that show on the order with who gave them, and cancels
/// that give the money back, cancel what Pay Later still has to collect, and can put the stock back.
/// </summary>
public sealed class OrderOperationsTests
{
    private static readonly DateTime _now = new(2026, 10, 18, 12, 0, 0, DateTimeKind.Utc);

    private readonly InMemoryOrderStore _orders = new();
    private readonly global::OrchardCore.Locking.Distributed.IDistributedLock _locks = new global::OrchardCore.Locking.LocalLock(NullLogger<global::OrchardCore.Locking.LocalLock>.Instance);
    private readonly InMemoryTimelineService _timeline = new();
    private readonly RecordingHandler _handler = new();

    [Fact]
    public async Task ARefund_ShowsOnTheOrder_Once_AndOnlyAFullRefundPutsTheStockBack()
    {
        var order = PaidOrder();
        var service = OrderService();

        Assert.True(await service.RecordRefundAsync(order, Refund("r1", 50m), restock: true, TestContext.Current.CancellationToken));
        Assert.Equal(OrderRefundStatus.PartiallyRefunded, order.RefundStatus);
        Assert.False(_handler.Refunds[^1].Restock);

        // Reported again when it is reconciled: counted once.
        Assert.False(await service.RecordRefundAsync(order, Refund("r1", 50m), restock: true, TestContext.Current.CancellationToken));

        Assert.True(await service.RecordRefundAsync(order, Refund("r2", 186.50m), restock: true, TestContext.Current.CancellationToken));
        Assert.Equal(OrderRefundStatus.Refunded, order.RefundStatus);
        Assert.Equal(236.50m, order.RefundedAmount);
        Assert.True(_handler.Refunds[^1].Restock);
        Assert.Equal(2, _handler.Refunds.Count);
    }

    [Fact]
    public async Task OnlyTheStore_CancelsAPaidOrder()
    {
        var order = PaidOrder();
        var service = OrderService();

        Assert.False(await service.CancelAsync(order, OrderCancelReason.CheckoutCanceled, TestContext.Current.CancellationToken));
        Assert.Equal(OrderStatus.Paid, order.Status);

        Assert.True(await service.CancelAsync(order, OrderCancelReason.CanceledByStore, restock: true, TestContext.Current.CancellationToken));
        Assert.Equal(OrderStatus.Canceled, order.Status);
        Assert.True(Assert.Single(_handler.Cancels).Restock);
    }

    [Fact]
    public async Task RefundingFromTheOrder_RefundsItsPayment_UpToWhatIsLeft()
    {
        var order = PaidOrder();
        var refunds = new List<RequestPaymentRefundContext>();
        var services = CardPaymentServices(refunds);
        var operations = Operations(services);

        var tooMuch = await operations.RefundAsync(order, 300m, "Too much", restock: false, "admin", TestContext.Current.CancellationToken);
        Assert.False(tooMuch.Succeeded);
        Assert.Empty(refunds);

        var result = await operations.RefundAsync(order, 50m, "Scratched strap", restock: false, "admin", TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded);
        Assert.Equal(50m, result.Refunded);
        var refund = Assert.Single(refunds);
        Assert.Equal(50m, refund.Amount);
        Assert.Equal("pi_1", refund.OriginalTransactionId);
        Assert.Equal("Scratched strap", refund.Reason);
    }

    [Theory]
    [InlineData("the order's own payment")]
    [InlineData("a payment of what is still owed")]
    public async Task CancelingAnOrder_WithAPaymentOnItsWay_IsRefusedBeforeAnythingChanges(string onItsWay)
    {
        // Arrange
        var order = PaidOrder();
        var pending = new PaymentAttempt { ItemId = "a2", SessionId = "session-1", State = PaymentAttemptState.Pending, IsOffSession = true, ProviderKey = "test", Currency = "USD" };
        var commands = new Mock<ITransactionCommandService>(MockBehavior.Strict);
        var transactions = new Mock<ITransactionStore>();
        transactions
            .Setup(value => value.PageAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<TransactionQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PageResult<Transaction>
            {
                Count = 1,
                Entries = [new Transaction { ItemId = "tx-1", Status = TransactionStatus.Outstanding, TotalAmount = 100m, Amount = 100m, Currency = "USD" }],
            });

        var attempts = new Mock<IPaymentAttemptStore>();
        attempts
            .Setup(value => value.GetBySessionAsync("session-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(onItsWay == "the order's own payment" ? [pending] : []);

        var inFlight = new Mock<IPaymentsInFlight>();
        inFlight
            .Setup(value => value.FindAsync("tx-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(onItsWay == "the order's own payment" ? null : pending);

        var refundService = new Mock<ICheckoutRefundService>(MockBehavior.Strict);
        var services = new ServiceCollection()
            .AddSingleton(commands.Object)
            .AddSingleton(transactions.Object)
            .AddSingleton(attempts.Object)
            .AddSingleton(inFlight.Object)
            .AddSingleton(refundService.Object)
            .BuildServiceProvider();
        var status = order.Status;

        // Act
        var result = await Operations(services).CancelAsync(order, "Out of stock", refund: true, restock: true, "admin", TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Contains("still being processed", Assert.Single(result.Errors), StringComparison.Ordinal);
        Assert.Equal(status, order.Status);
        Assert.Empty(_handler.Cancels);
    }

    [Fact]
    public async Task TwoRefundsOfTheSameOrderAtOnce_GiveTheCreditOnce()
    {
        // Arrange: a double submit of "refund as store credit".
        var order = PaidOrder();
        var started = new TaskCompletionSource();
        var finish = new TaskCompletionSource();
        var credited = 0;
        var refunder = new Mock<IOrderStoreCreditRefunder>();

        refunder.Setup(value => value.CanRefundAsync(It.IsAny<Order>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        refunder.Setup(value => value.RefundAsync(It.IsAny<Order>(), It.IsAny<decimal>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(async () =>
            {
                if (Interlocked.Increment(ref credited) == 1)
                {
                    started.TrySetResult();
                    await finish.Task;
                }

                return true;
            });

        var attempts = new Mock<IPaymentAttemptStore>();
        attempts
            .Setup(value => value.GetBySessionAsync("session-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync([new PaymentAttempt { ItemId = "a1", SessionId = "session-1", State = PaymentAttemptState.Succeeded, TransactionId = "pi_1", ProviderKey = "test", ConfirmedAmount = 215m, ConfirmedTaxAmount = 21.50m, Currency = "USD", CreatedUtc = _now }]);

        var refundStore = new Mock<IPaymentRefundStore>();
        refundStore.Setup(value => value.GetByOriginalTransactionAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var services = new ServiceCollection()
            .AddSingleton(refunder.Object)
            .AddSingleton(NoTenders())
            .AddSingleton(attempts.Object)
            .AddSingleton(refundStore.Object)
            .BuildServiceProvider();
        var operations = Operations(services);

        // Act
        var first = operations.RefundAsync(order, 200m, "Damaged", restock: false, "admin", asStoreCredit: true, TestContext.Current.CancellationToken);

        await Task.WhenAny(started.Task, first);
        Assert.True(started.Task.IsCompleted, "The first refund didn't reach the store credit.");

        // The first still holds the order's refund lock, so the second is answered at once without waiting for it. The
        // bound only turns a refund that waits for the lock into a failure instead of a hung test.
        var second = await operations
            .RefundAsync(order, 200m, "Damaged", restock: false, "admin", asStoreCredit: true, TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        finish.SetResult();

        await first;

        // Assert
        Assert.False(second.Succeeded);
        Assert.Equal(1, credited);
    }

    [Fact]
    public async Task CancelingAPayLaterOrder_CancelsWhatIsStillOwed_AndSaysWhoDidIt()
    {
        var order = PaidOrder();
        var commands = new Mock<ITransactionCommandService>();
        commands.Setup(value => value.CancelAsync("tx-1", It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new TransactionCommandResult());

        var transactions = new Mock<ITransactionStore>();
        transactions
            .Setup(value => value.PageAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<TransactionQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PageResult<Transaction>
            {
                Count = 1,
                Entries = [new Transaction { ItemId = "tx-1", Status = TransactionStatus.Outstanding, TotalAmount = 236.50m, Amount = 236.50m, Currency = "USD" }],
            });

        var services = new ServiceCollection()
            .AddSingleton(commands.Object)
            .AddSingleton(transactions.Object)
            .BuildServiceProvider();

        var money = await Operations(services).GetMoneyAsync(order, TestContext.Current.CancellationToken);
        Assert.Equal(236.50m, money.Outstanding);
        Assert.Equal(0m, money.Refundable);

        var result = await Operations(services).CancelAsync(order, "Out of stock", refund: true, restock: true, "admin", TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded);
        Assert.Equal(OrderStatus.Canceled, order.Status);
        Assert.Equal(OrderCancelReason.CanceledByStore, order.CancelReason);
        Assert.Equal("Out of stock", order.CancelNote);
        commands.Verify(value => value.CancelAsync("tx-1", "Out of stock", It.IsAny<CancellationToken>()), Times.Once);

        var note = Assert.Single(_timeline.Of(new RecordRef(OrderConstants.RecordKind, order.ItemId)));
        Assert.Equal("admin", note.AuthorName);
        Assert.Contains("Out of stock", note.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARefundStartedAnywhere_IsRecordedOnItsOrder_WithWhoGaveIt()
    {
        var order = PaidOrder();
        var scope = new OrderOperationScope { ActorName = "admin" };

        var sessions = new Mock<ICheckoutSessionStore>();
        sessions
            .Setup(value => value.GetManyAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new CheckoutSession { SessionId = "session-1", ReferenceType = CheckoutReferenceTypes.Order, ReferenceId = order.ItemId }]);

        var recorder = new OrderRefundRecorder(
            _orders,
            OrderService(),
            scope,
            new ServiceCollection().BuildServiceProvider(),
            Clock(),
            new PassThroughLocalizer<OrderRefundRecorder>(),
            sessions.Object);

        var refund = new PaymentRefund { ItemId = "refund-1", SessionId = "session-1", RefundGrossAmount = 50m, Currency = "USD", Reason = "Scratched strap" };

        await recorder.RefundSucceededAsync(refund, TestContext.Current.CancellationToken);
        await recorder.RefundSucceededAsync(refund, TestContext.Current.CancellationToken);

        Assert.Equal(50m, Assert.Single(order.Refunds).Amount);
        Assert.Equal(OrderRefundStatus.PartiallyRefunded, order.RefundStatus);

        var note = Assert.Single(_timeline.Of(new RecordRef(OrderConstants.RecordKind, order.ItemId)));
        Assert.Equal("admin", note.AuthorName);
        Assert.Equal(TimelineConstants.Kinds.Event, note.Kind);
        Assert.Equal(TimelineVisibility.Internal, note.Visibility);
        Assert.Contains("Scratched strap", note.Body, StringComparison.Ordinal);
    }

    private OrderService OrderService()
        => new(_orders, [_handler], new InMemoryNumberSequence(), _timeline, Clock(), NullLogger<OrderService>.Instance);

    private OrderOperationsService Operations(IServiceProvider services)
        => new(
            _orders,
            OrderService(),
            new OrderOperationScope(),
            confirmationSender: null,
            services.GetService<ICheckoutEngine>() ?? Mock.Of<ICheckoutEngine>(),
            services.GetService<ICheckoutTenderLedger>() ?? NoTenders(),
            services.GetService<ICheckoutRefundService>() ?? Mock.Of<ICheckoutRefundService>(),
            new OrderPayments(
                services.GetService<IPaymentAttemptStore>() ?? Mock.Of<IPaymentAttemptStore>(),
                services.GetService<IPaymentRefundStore>() ?? Mock.Of<IPaymentRefundStore>(),
                services.GetService<ICheckoutPaymentProviderResolver>() ?? Mock.Of<ICheckoutPaymentProviderResolver>()),
            _locks,
            Clock(),
            services,
            NullLogger<OrderOperationsService>.Instance,
            new PassThroughLocalizer<OrderOperationsService>());

    private static ICheckoutTenderLedger NoTenders()
    {
        var ledger = new Mock<ICheckoutTenderLedger>();
        ledger
            .Setup(value => value.GetRedeemedAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        return ledger.Object;
    }

    private static ServiceProvider CardPaymentServices(List<RequestPaymentRefundContext> refunds)
    {
        var attempts = new Mock<IPaymentAttemptStore>();
        attempts
            .Setup(value => value.GetBySessionAsync("session-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync([new PaymentAttempt { ItemId = "a1", SessionId = "session-1", State = PaymentAttemptState.Succeeded, TransactionId = "pi_1", ProviderKey = "test", ConfirmedAmount = 215m, ConfirmedTaxAmount = 21.50m, Currency = "USD", CreatedUtc = _now }]);

        var refundStore = new Mock<IPaymentRefundStore>();
        refundStore.Setup(value => value.GetByOriginalTransactionAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var refundService = new Mock<ICheckoutRefundService>();
        refundService
            .Setup(value => value.RequestRefundAsync(It.IsAny<RequestPaymentRefundContext>(), It.IsAny<CancellationToken>()))
            .Callback<RequestPaymentRefundContext, CancellationToken>((context, _) => refunds.Add(context))
            .ReturnsAsync((RequestPaymentRefundContext context, CancellationToken _) => new PaymentRefund { ItemId = "refund-" + refunds.Count, Status = RefundStatus.Succeeded, RefundGrossAmount = context.Amount ?? 0m, Currency = "USD" });

        return new ServiceCollection()
            .AddSingleton(attempts.Object)
            .AddSingleton(refundStore.Object)
            .AddSingleton(refundService.Object)
            .BuildServiceProvider();
    }

    private Order PaidOrder()
    {
        var order = new Order
        {
            ItemId = "order-1",
            OrderNumber = "261018-ABC123",
            Status = OrderStatus.Paid,
            Currency = "USD",
            Total = 236.50m,
            CheckoutSessionId = "session-1",
            CustomerEmail = "pat@example.test",
        };

        _orders.Orders.Add(order);

        return order;
    }

    private static OrderRefund Refund(string id, decimal amount)
        => new() { RefundId = id, Amount = amount, Currency = "USD", CreatedUtc = _now };

    private static IClock Clock()
    {
        var clock = new Mock<IClock>();
        clock.Setup(value => value.UtcNow).Returns(_now);

        return clock.Object;
    }

    private sealed class RecordingHandler : OrderEventHandlerBase
    {
        public List<OrderRefundedContext> Refunds { get; } = [];

        public List<OrderCanceledContext> Cancels { get; } = [];

        public override Task RefundedAsync(OrderRefundedContext context, CancellationToken cancellationToken = default)
        {
            Refunds.Add(context);

            return Task.CompletedTask;
        }

        public override Task CanceledAsync(OrderCanceledContext context, CancellationToken cancellationToken = default)
        {
            Cancels.Add(context);

            return Task.CompletedTask;
        }
    }

    private sealed class PassThroughLocalizer<T> : IStringLocalizer<T>
    {
        public LocalizedString this[string name]
            => new(name, name);

        public LocalizedString this[string name, params object[] arguments]
            => new(name, string.Format(System.Globalization.CultureInfo.InvariantCulture, name, arguments));

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures)
            => [];
    }
}
