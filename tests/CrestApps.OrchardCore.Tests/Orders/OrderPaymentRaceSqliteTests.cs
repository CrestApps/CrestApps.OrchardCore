using System.Reflection;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Carts.Core.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Handlers;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Handlers;
using CrestApps.OrchardCore.Orders.Core.Indexes;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Migrations;
using CrestApps.OrchardCore.Orders.Services;
using CrestApps.OrchardCore.Tests.Checkout;
using CrestApps.OrchardCore.Tests.Checkout.Fakes;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Core;
using CrestApps.OrchardCore.Transactions.Core.Indexes;
using CrestApps.OrchardCore.Transactions.Core.Services;
using CrestApps.OrchardCore.Transactions.Migrations;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Builders;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Orders;

/// <summary>
/// Payments of one order or transaction that meet: these run on a real store with a session for each request, because
/// what goes wrong is one request saving or trusting the copy it read before the other one committed.
/// </summary>
public sealed class OrderPaymentRaceSqliteTests : IAsyncLifetime
{
    private static readonly DateTime _now = new(2026, 12, 29, 12, 0, 0, DateTimeKind.Utc);

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"crestapps-order-payment-race-{Guid.NewGuid():N}.db");
    private readonly TestClock _clock = new(_now);
    private readonly LocalLock _lock = new(NullLogger<LocalLock>.Instance);
    private readonly InMemoryCheckoutSessionStore _sessions = new();
    private readonly InMemoryPaymentAttemptStore _attempts = new();
    private readonly List<string> _delivered = [];
    private Action _whenDelivered;
    private readonly List<PaymentIssue> _issues = [];
    private IStore _store;

    // The tenant every scope of a test runs in, kept until the test ends: a ShellContext nobody holds is finalized, and its
    // finalizer disposes the service provider that the other scopes still use.
    private ShellContext _shell;
    private readonly Dictionary<IServiceProvider, ShellContext> _shells = [];

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_path};Pooling=False"));
        _store.RegisterIndexes([new OrderIndexProvider()], OrderConstants.CollectionName);
        _store.RegisterIndexes([new TransactionIndexProvider()], TransactionsConstants.CollectionName);
        await _store.InitializeAsync(cancellationToken);
        await _store.InitializeCollectionAsync(OrderConstants.CollectionName, cancellationToken);
        await _store.InitializeCollectionAsync(TransactionsConstants.CollectionName, cancellationToken);

        await using var session = _store.CreateSession();
        var transaction = await session.BeginTransactionAsync(cancellationToken);
        await new OrderMigrations(steps: null) { SchemaBuilder = new SchemaBuilder(_store.Configuration, transaction) }.CreateAsync();
        await new TransactionMigrations { SchemaBuilder = new SchemaBuilder(_store.Configuration, transaction) }.CreateAsync();
        await transaction.CommitAsync(cancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _path);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task AnOrderPaidWhileAnAbandonedPaymentIsCanceled_StaysPaid_AndTheSecondPageIsRefused()
    {
        // Arrange: the first page began a payment and left it; it is old enough to be canceled for the second page.
        var cancellationToken = TestContext.Current.CancellationToken;

        await SaveAsync(new Order { ItemId = "order-1", OrderNumber = "1001", Status = OrderStatus.AwaitingPayment, Currency = "USD", CreatedUtc = _now });
        SeedSession("page-1", CheckoutReferenceTypes.Order, "order-1");
        SeedSession("page-2", CheckoutReferenceTypes.Order, "order-1");

        var first = await BeginOrderAsync("page-1", whileCanceling: null);
        await BeginAttemptAsync("page-1", CheckoutReferenceTypes.Order, "order-1");
        _clock.UtcNow += TimeSpan.FromMinutes(31);

        // Act: another request marks the order paid while the provider cancels.
        var second = await BeginOrderAsync("page-2", async () =>
        {
            await using var other = _store.CreateSession();
            var orders = new OrderStore(other);
            var paid = await orders.FindByIdAsync("order-1", cancellationToken);
            paid.Status = OrderStatus.Paid;
            paid.PaidUtc = _clock.UtcNow;
            await orders.UpdateAsync(paid, cancellationToken);
            await other.SaveChangesAsync(cancellationToken);
        });

        // Assert
        Assert.False(first.IsRefused);
        Assert.True(second.IsRefused);

        await using var session = _store.CreateSession();
        var order = await new OrderStore(session).FindByIdAsync("order-1", cancellationToken);

        Assert.Equal(OrderStatus.Paid, order.Status);
        Assert.NotNull(order.PaidUtc);
    }

    [Fact]
    public async Task AnOrderMovedToAnotherCurrencyWhileAnAbandonedPaymentIsCanceled_IsNotPaidInTheOldOne()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;

        await SaveAsync(new Order { ItemId = "order-1", OrderNumber = "1001", Status = OrderStatus.AwaitingPayment, Currency = "USD", Invoice = new OrderInvoice(), CreatedUtc = _now });
        SeedSession("page-1", CheckoutReferenceTypes.Order, "order-1");
        SeedSession("page-2", CheckoutReferenceTypes.Order, "order-1");

        await BeginOrderAsync("page-1", whileCanceling: null);
        await BeginAttemptAsync("page-1", CheckoutReferenceTypes.Order, "order-1");
        _clock.UtcNow += TimeSpan.FromMinutes(31);

        // Act: staff save the order in euros while the provider cancels.
        var second = await BeginOrderAsync("page-2", async () =>
        {
            await using var other = _store.CreateSession();
            var orders = new OrderStore(other);
            var edited = await orders.FindByIdAsync("order-1", cancellationToken);
            edited.Currency = "EUR";
            await orders.UpdateAsync(edited, cancellationToken);
            await other.SaveChangesAsync(cancellationToken);
        });

        // Assert
        Assert.Equal("This order is in EUR, and this page was opened before. Open the order again to pay it.", second.ErrorMessage);
    }

    [Fact]
    public async Task AnAbandonedPaymentCanceled_WithNothingElseHappening_LetsTheSecondPagePay()
    {
        // Arrange
        await SaveAsync(new Order { ItemId = "order-1", OrderNumber = "1001", Status = OrderStatus.AwaitingPayment, Currency = "USD", CreatedUtc = _now });
        SeedSession("page-1", CheckoutReferenceTypes.Order, "order-1");
        SeedSession("page-2", CheckoutReferenceTypes.Order, "order-1");

        await BeginOrderAsync("page-1", whileCanceling: null);
        await BeginAttemptAsync("page-1", CheckoutReferenceTypes.Order, "order-1");
        _clock.UtcNow += TimeSpan.FromMinutes(31);

        // Act
        var second = await BeginOrderAsync("page-2", () => Task.CompletedTask);

        // Assert
        Assert.False(second.IsRefused);

        await using var session = _store.CreateSession();
        var order = await new OrderStore(session).FindByIdAsync("order-1", TestContext.Current.CancellationToken);

        Assert.True(CrestApps.Core.ExtensibleEntityExtensions.TryGet<CheckoutPaymentHold>(order, out var hold));
        Assert.Equal("page-2", hold.SessionId);
    }

    [Fact]
    public async Task ATransactionPaidWhileAnAbandonedPaymentIsCanceled_StaysPaid_AndTheSecondPageIsRefused()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;

        await SaveAsync(Balance("invoice", 108m));
        SeedSettlement("page-1", "invoice", 108m);
        SeedSettlement("page-2", "invoice", 108m);

        var first = await BeginSettlementAsync("page-1", whileCanceling: null);
        await BeginAttemptAsync("page-1", TransactionsConstants.ReferenceTypes.Transaction, "invoice");
        _clock.UtcNow += TimeSpan.FromMinutes(31);

        // Act
        var second = await BeginSettlementAsync("page-2", async () =>
        {
            await using var other = _store.CreateSession();
            var transactions = new TransactionStore(other, _clock);
            var paid = await transactions.FindByIdAsync("invoice", cancellationToken);
            paid.Status = TransactionStatus.Paid;
            paid.AmountPaid = 108m;
            await transactions.UpdateAsync(paid, cancellationToken);
            await other.SaveChangesAsync(cancellationToken);
        });

        // Assert
        Assert.False(first.IsRefused);
        Assert.True(second.IsRefused);

        await using var session = _store.CreateSession();
        var transaction = await new TransactionStore(session, _clock).FindByIdAsync("invoice", cancellationToken);

        Assert.Equal(TransactionStatus.Paid, transaction.Status);
        Assert.Equal(108m, transaction.AmountPaid);
    }

    [Fact]
    public async Task TwoBalancesOfAnOrder_PaidAtTheSameMoment_ReleaseTheOrderOnce()
    {
        // Arrange
        await SaveAsync(
            new Order { ItemId = "order-1", OrderNumber = "1001", Status = OrderStatus.Paid, PaymentDeferred = true, Currency = "USD", CreatedUtc = _now },
            Balance("purchase", 500m, "order-1"),
            Balance("plan", 5m, "order-1", new TransactionRecurrence { CycleNumber = 1, PeriodStartUtc = _now }));

        await using var services = CreateServices();
        using var writes = new SemaphoreSlim(1, 1);
        var bothRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reads = 0;

        // Each payment decides before the other is committed, so each sees the other balance owed.
        Task PayAsync(string transactionId) => PayInScopeAsync(transactionId, writes, async () =>
        {
            if (Interlocked.Increment(ref reads) == 2)
            {
                bothRead.SetResult();
            }

            await bothRead.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        });

        // Act
        await Task.WhenAll(PayAsync("purchase"), PayAsync("plan"));

        // Assert
        Assert.Equal(["order-1"], _delivered);

        await using var session = _store.CreateSession();
        var order = await new OrderStore(session).FindByIdAsync("order-1", TestContext.Current.CancellationToken);

        Assert.True(order.IsPaymentCollected);
        Assert.Equal(_now, order.PaymentSettledUtc);
    }

    [Fact]
    public async Task OneOfTwoBalancesPaid_KeepsTheOrder_UntilTheOtherIs()
    {
        // Arrange
        await SaveAsync(
            new Order { ItemId = "order-1", OrderNumber = "1001", Status = OrderStatus.Paid, PaymentDeferred = true, Currency = "USD", CreatedUtc = _now },
            Balance("purchase", 500m, "order-1"),
            Balance("plan", 5m, "order-1", new TransactionRecurrence { CycleNumber = 1, PeriodStartUtc = _now }));

        await using var services = CreateServices();
        using var writes = new SemaphoreSlim(1, 1);

        // Act
        await PayInScopeAsync("plan", writes, () => Task.CompletedTask);
        var afterThePlan = _delivered.Count;
        await PayInScopeAsync("purchase", writes, () => Task.CompletedTask);

        // Assert
        Assert.Equal(0, afterThePlan);
        Assert.Equal(["order-1"], _delivered);
    }

    /// <summary>
    /// Issue 1798, item 12: the look each payment takes after its commit is kept in memory, so a site that stopped at that
    /// moment lost it, and an order whose balances were both paid stayed undelivered with nothing to say so. The sweep finds
    /// it and delivers it, once.
    /// </summary>
    [Fact]
    public async Task AnOrderWhoseLookAfterThePaymentsWasLost_IsDeliveredByTheSweep_Once()
    {
        // Arrange: both payments committed, and the work they deferred never ran.
        await SaveAsync(
            new Order { ItemId = "order-1", OrderNumber = "1001", Status = OrderStatus.Paid, PaymentDeferred = true, Currency = "USD", CreatedUtc = _now },
            Balance("purchase", 500m, "order-1"),
            Balance("plan", 5m, "order-1", new TransactionRecurrence { CycleNumber = 1, PeriodStartUtc = _now }));

        await using var services = CreateServices();
        await PayBothWithoutTheLookAsync(services);
        Assert.Empty(_delivered);

        // Act
        _clock.UtcNow = _now.AddMinutes(1);
        var tooSoon = await SweepAsync(services);
        _clock.UtcNow = _now.AddMinutes(15);
        var first = await SweepAsync(services);
        var second = await SweepAsync(services);

        // Assert: a payment just made is left to its own look.
        Assert.Equal((0, 1, 0), (tooSoon, first, second));
        Assert.Equal(["order-1"], _delivered);

        await using var session = _store.CreateSession();
        Assert.True((await new OrderStore(session).FindByIdAsync("order-1", TestContext.Current.CancellationToken)).IsPaymentCollected);
    }

    /// <summary>
    /// The sweep leaves alone an order that still owes a balance, one that was canceled, and one the store gave the money back
    /// for in full: a refund as store credit leaves its balance paid.
    /// </summary>
    [Fact]
    public async Task TheSweep_DeliversNothingThatIsStillOwedCanceledOrRefunded()
    {
        // Arrange
        var paid = Balance("paid", 5m, "owing");
        var canceled = Balance("canceled", 5m, "canceled-order");
        var refunded = Balance("refunded", 5m, "refunded-order");
        paid.Status = canceled.Status = refunded.Status = TransactionStatus.Paid;
        paid.SettledUtc = canceled.SettledUtc = refunded.SettledUtc = _now;

        await SaveAsync(
            new Order { ItemId = "owing", OrderNumber = "1001", Status = OrderStatus.Paid, PaymentDeferred = true, Currency = "USD", CreatedUtc = _now },
            new Order { ItemId = "canceled-order", OrderNumber = "1002", Status = OrderStatus.Canceled, PaymentDeferred = true, Currency = "USD", CreatedUtc = _now },
            new Order { ItemId = "refunded-order", OrderNumber = "1003", Status = OrderStatus.Paid, Total = 5m, Refunds = [new OrderRefund { Amount = 5m }], PaymentDeferred = true, Currency = "USD", CreatedUtc = _now },
            refunded,
            paid,
            Balance("owed", 500m, "owing"),
            canceled);

        await using var services = CreateServices();
        _clock.UtcNow = _now.AddMinutes(15);

        // Act
        var released = await SweepAsync(services);

        // Assert
        Assert.Equal(0, released);
        Assert.Empty(_delivered);
    }

    /// <summary>
    /// An order paid long ago that staff delivered by hand still says that it holds something back. A change of its balance
    /// that has nothing to do with the payment, such as merging the guest into an account, must not deliver it again.
    /// </summary>
    [Theory]
    [InlineData(TransactionStatus.Paid)]
    [InlineData(TransactionStatus.Canceled)]
    public async Task TheSweep_LooksAtWhenABalanceWasPaidOrClosed_NotAtWhenItWasLastChanged(TransactionStatus last)
    {
        // Arrange: both ended a month ago, and one was saved again now.
        var purchase = Balance("purchase", 500m, "order-1");
        purchase.Status = TransactionStatus.Paid;
        purchase.SettledUtc = _now;

        var plan = Balance("plan", 5m, "order-1", new TransactionRecurrence { CycleNumber = 1, PeriodStartUtc = _now });
        plan.Status = last;
        plan.SettledUtc = last == TransactionStatus.Paid ? _now : null;
        plan.Events.Add(new TransactionEvent { Type = last == TransactionStatus.Paid ? TransactionEventType.StatusChanged : TransactionEventType.Canceled, CreatedUtc = _now });

        await SaveAsync(new Order { ItemId = "order-1", OrderNumber = "1001", Status = OrderStatus.Paid, PaymentDeferred = true, Currency = "USD", CreatedUtc = _now }, purchase, plan);

        await using var services = CreateServices();
        _clock.UtcNow = _now.AddDays(30);

        await using (var session = _store.CreateSession())
        {
            var store = new TransactionStore(session, _clock);
            var changed = await store.FindByIdAsync("plan", TestContext.Current.CancellationToken);
            changed.OwnerId = "account-1";
            await store.UpdateAsync(changed, TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        // Act
        _clock.UtcNow = _now.AddDays(30).AddMinutes(15);
        var released = await SweepAsync(services);

        // Assert
        Assert.Equal(0, released);
        Assert.Empty(_delivered);
    }

    /// <summary>
    /// A delivery can send an e-mail with something that is only valid once it is saved, such as a gift card's code. A site
    /// that stops meanwhile finishes the order it is at, and leaves the others to the next sweep.
    /// </summary>
    [Fact]
    public async Task TheSweep_FinishesTheOrderItIsAt_WhenTheSiteStops()
    {
        // Arrange
        foreach (var id in new[] { "order-1", "order-2" })
        {
            var balance = Balance("balance-" + id, 5m, id);
            balance.CheckoutSessionId = "session-" + id;
            balance.Status = TransactionStatus.Paid;
            balance.SettledUtc = _now;
            await SaveAsync(new Order { ItemId = id, OrderNumber = id, Status = OrderStatus.Paid, PaymentDeferred = true, Currency = "USD", CreatedUtc = _now }, balance);
        }

        using var stopping = new CancellationTokenSource();
        _whenDelivered = stopping.Cancel;
        await using var services = CreateServices();
        _clock.UtcNow = _now.AddMinutes(15);

        // Act
        await SweepAsync(services, stopping);

        // Assert
        var delivered = Assert.Single(_delivered);

        await using var session = _store.CreateSession();
        Assert.True((await new OrderStore(session).FindByIdAsync(delivered, TestContext.Current.CancellationToken)).IsPaymentCollected);
    }

    /// <summary>
    /// A lock or a store that times out at one order is that order's problem: the others are still delivered. The time-out
    /// looks like a sweep that was asked to stop, which it wasn't.
    /// </summary>
    [Fact]
    public async Task TheSweep_GoesOn_WhenOneOrderTimesOut()
    {
        // Arrange
        foreach (var id in new[] { "order-1", "order-2" })
        {
            var balance = Balance("balance-" + id, 5m, id);
            balance.CheckoutSessionId = "session-" + id;
            balance.Status = TransactionStatus.Paid;
            balance.SettledUtc = _now;
            await SaveAsync(new Order { ItemId = id, OrderNumber = id, Status = OrderStatus.Paid, PaymentDeferred = true, Currency = "USD", CreatedUtc = _now }, balance);
        }

        // The first order that is looked at times out, whichever it is.
        var calls = 0;
        var locks = new Mock<IDistributedLock>();
        locks.Setup(value => value.TryAcquireLockAsync(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<TimeSpan?>()))
            .Returns((string key, TimeSpan timeout, TimeSpan? expiration) => Interlocked.Increment(ref calls) == 1
                ? throw new TaskCanceledException("The lock's store didn't answer in time.")
                : _lock.TryAcquireLockAsync(key, timeout, expiration));

        await using var services = CreateServices(locks.Object);
        _clock.UtcNow = _now.AddMinutes(15);

        // Act
        var released = await SweepAsync(services);

        // Assert
        Assert.Equal(1, released);
        Assert.Single(_delivered);
    }

    /// <summary>
    /// The end of the last balance still owed beside one already paid releases the order too, so a look lost then is made
    /// up for as well.
    /// </summary>
    [Fact]
    public async Task TheSweep_DeliversAnOrder_WhoseLastOwedBalanceWasJustCanceled()
    {
        // Arrange
        var purchase = Balance("purchase", 500m, "order-1");
        purchase.Status = TransactionStatus.Paid;
        purchase.SettledUtc = _now.AddDays(-30);

        var plan = Balance("plan", 5m, "order-1", new TransactionRecurrence { CycleNumber = 1, PeriodStartUtc = _now });
        plan.Status = TransactionStatus.Canceled;
        plan.Events.Add(new TransactionEvent { Type = TransactionEventType.Canceled, CreatedUtc = _now });

        await SaveAsync(new Order { ItemId = "order-1", OrderNumber = "1001", Status = OrderStatus.Paid, PaymentDeferred = true, Currency = "USD", CreatedUtc = _now }, purchase, plan);

        await using var services = CreateServices();
        _clock.UtcNow = _now.AddMinutes(15);

        // Act
        var released = await SweepAsync(services);

        // Assert
        Assert.Equal(1, released);
        Assert.Equal(["order-1"], _delivered);
    }

    /// <summary>
    /// Issue 1798, item 12: a paid order whose lock was busy was only written to the log, and never looked at again. The lock
    /// is often held by the request that is delivering that very order, so staff are told nothing; the sweep looks again.
    /// </summary>
    [Fact]
    public async Task ALookAtAnOrderWhoseLockIsBusy_TellsStaffNothing_AndTheSweepMakesUpForIt()
    {
        // Arrange
        var purchase = Balance("purchase", 500m, "order-1");
        var plan = Balance("plan", 5m, "order-1", new TransactionRecurrence { CycleNumber = 1, PeriodStartUtc = _now });
        purchase.Status = plan.Status = TransactionStatus.Paid;
        purchase.SettledUtc = plan.SettledUtc = _now;

        await SaveAsync(new Order { ItemId = "order-1", OrderNumber = "1001", Status = OrderStatus.Paid, PaymentDeferred = true, Currency = "USD", Total = 505m, CreatedUtc = _now }, purchase, plan);

        await using var busy = CreateServices(new BusyLock());
        await using var free = CreateServices();

        // Act
        var whileBusy = false;
        await new ShellScope(_shells[busy]).UsingServiceScopeAsync(async scope =>
            whileBusy = await scope.ServiceProvider.GetRequiredService<OrderSettlementRecheck>().CheckAsync("order-1", "session-1", TestContext.Current.CancellationToken));

        _clock.UtcNow = _now.AddMinutes(15);
        var swept = await SweepAsync(free);

        // Assert
        Assert.False(whileBusy);
        Assert.Equal(1, swept);
        Assert.Equal(["order-1"], _delivered);
        Assert.Empty(_issues);
    }

    // Two balances paid at the same moment, each seeing the other owed, by a site that stops before the work they deferred.
    private async Task PayBothWithoutTheLookAsync(ServiceProvider services)
    {
        using var writes = new SemaphoreSlim(1, 1);
        var bothRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reads = 0;

        Task PayAsync(string transactionId) => PayInScopeAsync(_shells[services], transactionId, writes, async () =>
        {
            if (Interlocked.Increment(ref reads) == 2)
            {
                bothRead.SetResult();
            }

            await bothRead.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        }, runDeferred: false);

        await Task.WhenAll(PayAsync("purchase"), PayAsync("plan"));
    }

    private async Task<int> SweepAsync(ServiceProvider services, CancellationTokenSource stopping = null)
    {
        var released = 0;

        await new ShellScope(_shells[services]).UsingServiceScopeAsync(async scope =>
            released = await scope.ServiceProvider.GetRequiredService<OrderSettlementSweeper>().SweepAsync(stopping?.Token ?? TestContext.Current.CancellationToken));

        return released;
    }

    /// <summary>
    /// Issue 1794: what a canceled checkout held is let go after it is canceled, and that work is rolled back when it meets
    /// someone else's. The record of the money its payment took is saved with the cancellation, so it stays.
    /// </summary>
    [Fact]
    public async Task ACanceledCheckoutsPayment_StaysRecorded_WhenWhatTheCheckoutHeldCantBeLetGo()
    {
        // Arrange: the payment succeeded and its checkout never completed.
        var cancellationToken = TestContext.Current.CancellationToken;

        await SaveAsync(
            new Order { ItemId = "order-1", OrderNumber = "1001", Status = OrderStatus.Canceled, CreatedUtc = _now },
            new Order { ItemId = "order-2", OrderNumber = "1002", Status = OrderStatus.Draft, CreatedUtc = _now });
        SeedSession("page-1", CheckoutReferenceTypes.Order, "order-1");
        await PayAsync("page-1", "pi_1");

        await using var session = _store.CreateSession();
        await using var services = IssueServices(session);
        var orders = new OrderStore(session);

        var conflict = new Mock<CheckoutHandlerBase> { CallBase = true };
        conflict.Setup(handler => handler.CanceledAsync(It.IsAny<CheckoutFlowCanceledContext>())).Returns(async () =>
        {
            var stale = await orders.FindByIdAsync("order-2", cancellationToken);

            await using var other = _store.CreateSession();
            var others = new OrderStore(other);
            var current = await others.FindByIdAsync("order-2", cancellationToken);
            current.CustomerName = "Someone else";
            await others.UpdateAsync(current, cancellationToken);
            await other.SaveChangesAsync(cancellationToken);

            stale.CustomerName = "This checkout";
            await orders.UpdateAsync(stale, cancellationToken);
        });

        var engine = CancelingEngine(session, services.GetRequiredService<IPaymentIssueRecorder>(), conflict.Object);

        // Act
        var result = await engine.CancelAsync("page-1", "The store canceled the order.", cancellationToken);

        // Assert: the other handler's work lost, and the money is still listed for the store.
        Assert.Equal(CheckoutCompletionStatus.Canceled, result.Status);

        await using var after = _store.CreateSession();
        Assert.Equal("Someone else", (await new OrderStore(after).FindByIdAsync("order-2", cancellationToken)).CustomerName);

        var issue = Assert.Single(await after.Query<PaymentIssue>().ListAsync(cancellationToken));
        Assert.Equal((PaymentIssueKinds.PaymentNotApplied, "page-1", "pi_1", 108m), (issue.Kind, issue.ReferenceId, issue.ProviderReference, issue.Amount));
    }

    /// <summary>
    /// A checkout took two payments and the second can't be recorded, so the checkout isn't canceled. What was written for the
    /// first one is let go of too: kept by the caller's next save, it would be recorded again when the checkout is canceled.
    /// </summary>
    [Fact]
    public async Task ACheckoutThatCantBeCanceled_KeepsNothingOfTheTry()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;

        await SaveAsync(new Order { ItemId = "order-1", OrderNumber = "1001", Status = OrderStatus.Canceled, CreatedUtc = _now });
        SeedSession("page-1", CheckoutReferenceTypes.Order, "order-1");
        await PayAsync("page-1", "pi_1");
        await PayAsync("page-1", "pi_2");

        await using var session = _store.CreateSession();
        await using var services = IssueServices(session);
        var real = services.GetRequiredService<IPaymentIssueRecorder>();
        var saved = 0;
        var recorder = new Mock<IPaymentIssueRecorder>();
        recorder
            .Setup(value => value.RecordAsync(It.IsAny<PaymentIssue>(), It.IsAny<CancellationToken>()))
            .Returns((PaymentIssue issue, CancellationToken token) => ++saved == 1 ? real.RecordAsync(issue, token) : Task.FromResult(false));

        // Act: the caller goes on, and saves what it has.
        await Assert.ThrowsAsync<InvalidOperationException>(() => CancelingEngine(session, recorder.Object).CancelAsync("page-1", "The store canceled the order.", cancellationToken));
        await session.SaveChangesAsync(cancellationToken);

        // Assert
        Assert.Equal(2, saved);
        Assert.Equal(CheckoutSessionStatus.Pending, (await _sessions.GetAsync("page-1", cancellationToken)).Status);

        await using var after = _store.CreateSession();
        Assert.Empty(await after.Query<PaymentIssue>().ListAsync(cancellationToken));
    }

    /// <summary>
    /// Canceling an order saves it, then cancels its checkouts, which can take a while at a provider, and then writes its note.
    /// A refund another request recorded on the order meanwhile was overwritten by the copy read before.
    /// </summary>
    [Fact]
    public async Task ARefundRecordedWhileAnOrdersCheckoutsAreCanceled_IsKept()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;

        await SaveAsync(new Order { ItemId = "order-1", OrderNumber = "1001", Status = OrderStatus.AwaitingPayment, Currency = "USD", CheckoutSessionId = "page-1", CreatedUtc = _now });
        SeedSession("page-1", CheckoutReferenceTypes.Order, "order-1");

        var engine = new Mock<ICheckoutEngine>();
        engine.Setup(value => value.CancelAsync("page-1", It.IsAny<string>(), It.IsAny<CancellationToken>())).Returns(async () =>
        {
            await using var other = _store.CreateSession();
            var others = new OrderStore(other);
            var current = await others.FindByIdAsync("order-1", cancellationToken);
            current.Refunds.Add(new OrderRefund { RefundId = "refund-1", Amount = 40m, Currency = "USD" });
            await others.UpdateAsync(current, cancellationToken);
            await other.SaveChangesAsync(cancellationToken);

            return new CheckoutCompletionResult { Status = CheckoutCompletionStatus.Canceled };
        });

        await using var session = _store.CreateSession();
        await using var services = new ServiceCollection().BuildServiceProvider();
        var orders = new OrderStore(session);
        var timeline = new InMemoryTimelineService();
        var tenders = new Mock<ICheckoutTenderLedger>();
        tenders.Setup(value => value.GetRedeemedAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var operations = new OrderOperationsService(
            orders,
            new OrderService(orders, [], new InMemoryNumberSequence(), timeline, _clock, NullLogger<OrderService>.Instance),
            new OrderOperationScope(),
            confirmationSender: null,
            engine.Object,
            tenders.Object,
            Mock.Of<ICheckoutRefundService>(),
            new OrderPayments(_attempts, new InMemoryPaymentRefundStore(), Mock.Of<ICheckoutPaymentProviderResolver>(), _sessions),
            _lock,
            session,
            _clock,
            services,
            NullLogger<OrderOperationsService>.Instance,
            new PassThroughStringLocalizer<OrderOperationsService>());

        // Act
        var result = await operations.CancelAsync(await orders.FindByIdAsync("order-1", cancellationToken), "Out of stock", refund: false, restock: false, "admin", cancellationToken);
        await session.SaveChangesAsync(cancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Single(timeline.Entries);

        await using var after = _store.CreateSession();
        var saved = await new OrderStore(after).FindByIdAsync("order-1", cancellationToken);
        Assert.Equal(OrderStatus.Canceled, saved.Status);
        Assert.Equal("refund-1", Assert.Single(saved.Refunds).RefundId);
    }

    private static Transaction Balance(string id, decimal amount, string orderId = null, TransactionRecurrence recurrence = null)
        => new()
        {
            ItemId = id,
            Title = "Invoice",
            ReferenceType = orderId is null ? null : CheckoutReferenceTypes.Order,
            ReferenceId = orderId,
            CheckoutSessionId = orderId is null ? null : "session-1",
            Currency = "USD",
            Amount = amount,
            TotalAmount = amount,
            Status = TransactionStatus.Outstanding,
            Recurrence = recurrence,
            CreatedUtc = _now,
            UpdatedUtc = _now,
        };

    private async Task SaveAsync(params object[] records)
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await using var session = _store.CreateSession();

        foreach (var record in records)
        {
            if (record is Order order)
            {
                await new OrderStore(session).CreateAsync(order, cancellationToken);
            }
            else
            {
                await new TransactionStore(session, _clock).CreateAsync((Transaction)record, cancellationToken);
            }
        }

        await session.SaveChangesAsync(cancellationToken);
    }

    private async Task PayAsync(string sessionId, string transactionId)
        => await _attempts.CreateAsync(new PaymentAttempt { ItemId = "attempt-" + transactionId, SessionId = sessionId, ProviderKey = "card", State = PaymentAttemptState.Succeeded, TransactionId = transactionId, ConfirmedAmount = 108m, Currency = "USD" }, TestContext.Current.CancellationToken);

    // The payment issues as a site saves them, in the session of the request.
    private ServiceProvider IssueServices(ISession session)
        => new ServiceCollection()
            .AddLogging()
            .AddSingleton<IClock>(_clock)
            .AddSingleton(session)
            .AddPaymentIssues()
            .BuildServiceProvider();

    // The engine that cancels an order's checkout, with the order's own handler first.
    private DefaultCheckoutEngine CancelingEngine(ISession session, IPaymentIssueRecorder recorder, params ICheckoutHandler[] otherHandlers)
    {
        var providers = Mock.Of<ICheckoutPaymentProviderResolver>();
        var orderHandler = new OrderCheckoutHandler(new OrderStore(session), Mock.Of<IOrderService>(), [], Mock.Of<ICartStore>(), providers, _clock, NullLogger<OrderCheckoutHandler>.Instance, new PassThroughStringLocalizer<OrderCheckoutHandler>(), _attempts, recorder, new InMemoryPaymentRefundStore());

        return new DefaultCheckoutEngine(_sessions, _attempts, providers, Mock.Of<ICheckoutRecurringPaymentProviderResolver>(), Mock.Of<ICheckoutReconciliationService>(), Mock.Of<ICheckoutRefundService>(), [orderHandler, .. otherHandlers], _lock, session, _clock, NullLogger<DefaultCheckoutEngine>.Instance);
    }

    private void SeedSession(string sessionId, string referenceType, string referenceId)
        => _sessions.Seed(new() { SessionId = sessionId, ReferenceType = referenceType, ReferenceId = referenceId, Status = CheckoutSessionStatus.Pending, Currency = "USD" });

    private void SeedSettlement(string sessionId, string transactionId, decimal amount)
    {
        var session = new CheckoutSession
        {
            SessionId = sessionId,
            ReferenceType = TransactionsConstants.ReferenceTypes.Transaction,
            ReferenceId = transactionId,
            Status = CheckoutSessionStatus.Pending,
            Currency = "USD",
            SettlesExistingBalance = true,
        };

        session.Steps.Add(new CheckoutFlowStep
        {
            Key = TransactionsConstants.SettlementStepKey,
            BillingItems = [new BillingItem { ItemId = transactionId, Amount = amount, ExcludeFromTax = true }],
        });

        _sessions.Seed(session);
    }

    private async Task BeginAttemptAsync(string sessionId, string referenceType, string referenceId)
        => await _attempts.CreateAsync(new PaymentAttempt
        {
            ItemId = "attempt-" + sessionId,
            SessionId = sessionId,
            ObligationId = CheckoutObligations.OneTime,
            ProviderKey = TestCheckoutPaymentProvider.ProviderKey,
            ReferenceType = referenceType,
            ReferenceId = referenceId,
            ExpectedAmount = 108m,
            Currency = "USD",
            State = PaymentAttemptState.Pending,
            CreatedUtc = _clock.UtcNow,
            UpdatedUtc = _clock.UtcNow,
        }, TestContext.Current.CancellationToken);

    private Task<CheckoutPaymentBeginningContext> BeginOrderAsync(string sessionId, Func<Task> whileCanceling)
        => BeginAsync(sessionId, whileCanceling, (session, holds) => new OrderPaymentGate(
            new OrderStore(session),
            holds,
            _lock,
            session,
            new OrderCurrencyFixture().Create(),
            new OrderCurrencyFixture().CreateIssues(),
            new PassThroughStringLocalizer<OrderPaymentGate>()));

    private Task<CheckoutPaymentBeginningContext> BeginSettlementAsync(string sessionId, Func<Task> whileCanceling)
        => BeginAsync(sessionId, whileCanceling, (session, holds) => ActivatorUtilities.CreateInstance<TransactionSettlementPaymentGate>(new ServiceCollection()
            .AddSingleton<ITransactionManager>(new TransactionManager(new TransactionStore(session, _clock), [], new ServiceCollection().BuildServiceProvider(), NullLogger<CatalogManager<Transaction>>.Instance))
            .AddSingleton<IPaymentAttemptStore>(_attempts)
            .AddSingleton<ICheckoutSessionStore>(_sessions)
            .AddSingleton<IDistributedLock>(_lock)
            .AddSingleton(holds)
            .AddSingleton(session)
            .AddSingleton<IClock>(_clock)
            .AddSingleton<IStringLocalizer<TransactionSettlementPaymentGate>>(new PassThroughStringLocalizer<TransactionSettlementPaymentGate>())
            .BuildServiceProvider()));

    // One request that presses Pay: its own session, which canceling an abandoned payment commits, as the real one does.
    private async Task<CheckoutPaymentBeginningContext> BeginAsync(string sessionId, Func<Task> whileCanceling, Func<ISession, ICheckoutPaymentHoldService, ICheckoutPaymentGate> createGate)
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await using var session = _store.CreateSession();

        var release = new Mock<ICheckoutPaymentReleaseService>();
        release.Setup(service => service.ReleaseAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).Returns(async () =>
        {
            await whileCanceling();
            await session.SaveChangesAsync(cancellationToken);

            return CheckoutPaymentReleaseResult.Released;
        });

        var gate = createGate(session, new CheckoutPaymentHoldService(_attempts, _sessions, release.Object, _lock, _clock));
        var context = new CheckoutPaymentBeginningContext(new CheckoutFlow(await _sessions.GetAsync(sessionId, cancellationToken)), TestCheckoutPaymentProvider.ProviderKey);

        await gate.BeginningAsync(context, cancellationToken);

        return context;
    }

    private ServiceProvider CreateServices(IDistributedLock distributedLock = null)
    {
        var issues = new Mock<IPaymentIssueRecorder>();
        issues.Setup(recorder => recorder.RecordAsync(It.IsAny<PaymentIssue>(), It.IsAny<CancellationToken>()))
            .Callback((PaymentIssue issue, CancellationToken _) => _issues.Add(issue))
            .ReturnsAsync(true);

        var delivery = new Mock<IOrderEventHandler>();
        delivery.Setup(handler => handler.PaymentSettledAsync(It.IsAny<OrderPaidContext>(), It.IsAny<CancellationToken>()))
            .Callback((OrderPaidContext context, CancellationToken _) =>
            {
                _delivered.Add(context.Order.ItemId);
                _whenDelivered?.Invoke();
            })
            .Returns(Task.CompletedTask);

        var shellHost = new Mock<IShellHost>();
        var services = new ServiceCollection()
            .AddLogging()
            .AddScoped(_ => _store.CreateSession())
            .AddScoped<IOrderStore>(provider => new OrderStore(provider.GetRequiredService<ISession>()))
            .AddScoped<ITransactionStore>(provider => new TransactionStore(provider.GetRequiredService<ISession>(), _clock))
            .AddSingleton(delivery.Object)
            .AddSingleton<IClock>(_clock)
            .AddSingleton(distributedLock ?? _lock)
            .AddSingleton(issues.Object)
            .AddSingleton(shellHost.Object)
            .AddSingleton(new ShellSettings { Name = "Default" })
            .AddSingleton<IStringLocalizer<OrderPaymentSettledTransactionHandler>>(new PassThroughStringLocalizer<OrderPaymentSettledTransactionHandler>())
            .AddScoped<OrderPaymentSettledTransactionHandler>()
            .AddScoped<OrderSettlementRecheck>()
            .AddScoped<OrderSettlementSweeper>()
            .BuildServiceProvider();

        var shell = new ShellContext
        {
            Settings = services.GetRequiredService<ShellSettings>(),
            ServiceProvider = services,
            IsActivated = true,
        };

        _shell = _shells[services] = shell;
        shellHost.Setup(host => host.GetScopeAsync(It.IsAny<ShellSettings>())).ReturnsAsync(() => new ShellScope(shell));

        return services;
    }

    // One request that pays a balance: it decides, commits, and then runs the work it deferred, as a tenant's scope does.
    private Task PayInScopeAsync(string transactionId, SemaphoreSlim writes, Func<Task> beforeCommit, bool runDeferred = true)
        => PayInScopeAsync(_shell, transactionId, writes, beforeCommit, runDeferred);

    private static async Task PayInScopeAsync(ShellContext shell, string transactionId, SemaphoreSlim writes, Func<Task> beforeCommit, bool runDeferred)
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await new ShellScope(shell).UsingServiceScopeAsync(async scope =>
        {
            var transactions = scope.ServiceProvider.GetRequiredService<ITransactionStore>();
            var transaction = await transactions.FindByIdAsync(transactionId, cancellationToken);
            transaction.Status = TransactionStatus.Paid;
            transaction.SettledUtc = _now;

            await scope.ServiceProvider.GetRequiredService<OrderPaymentSettledTransactionHandler>()
                .StatusChangedAsync(transaction, TransactionStatus.Outstanding, TransactionStatus.Paid, cancellationToken);
            await beforeCommit();

            await writes.WaitAsync(cancellationToken);

            try
            {
                await transactions.UpdateAsync(transaction, cancellationToken);
                await scope.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);

                if (!runDeferred)
                {
                    return;
                }

                var deferred = (IEnumerable<Func<ShellScope, Task>>)typeof(ShellScope)
                    .GetField("_deferredTasks", BindingFlags.NonPublic | BindingFlags.Instance)
                    .GetValue(ShellScope.Current);

                foreach (var task in deferred?.ToArray() ?? [])
                {
                    await task(ShellScope.Current);
                }
            }
            finally
            {
                writes.Release();
            }
        });
    }

    // A lock another request holds for longer than anyone waits.
    private sealed class BusyLock : IDistributedLock
    {
        public Task<ILocker> AcquireLockAsync(string key, TimeSpan? expiration = null)
            => throw new NotSupportedException();

        public Task<(ILocker locker, bool locked)> TryAcquireLockAsync(string key, TimeSpan timeout, TimeSpan? expiration = null)
            => Task.FromResult<(ILocker, bool)>((null, false));

        public Task<bool> IsLockAcquiredAsync(string key)
            => Task.FromResult(true);
    }
}
