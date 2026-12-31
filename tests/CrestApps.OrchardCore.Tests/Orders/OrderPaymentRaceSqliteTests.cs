using System.Reflection;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Services;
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
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.Transactions;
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
    private IStore _store;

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
        Task PayAsync(string transactionId) => PayInScopeAsync(services, transactionId, writes, async () =>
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
        await PayInScopeAsync(services, "plan", writes, () => Task.CompletedTask);
        var afterThePlan = _delivered.Count;
        await PayInScopeAsync(services, "purchase", writes, () => Task.CompletedTask);

        // Assert
        Assert.Equal(0, afterThePlan);
        Assert.Equal(["order-1"], _delivered);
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

    private ServiceProvider CreateServices()
    {
        var delivery = new Mock<IOrderEventHandler>();
        delivery.Setup(handler => handler.PaymentSettledAsync(It.IsAny<OrderPaidContext>(), It.IsAny<CancellationToken>()))
            .Callback((OrderPaidContext context, CancellationToken _) => _delivered.Add(context.Order.ItemId))
            .Returns(Task.CompletedTask);

        var shellHost = new Mock<IShellHost>();
        var services = new ServiceCollection()
            .AddLogging()
            .AddScoped(_ => _store.CreateSession())
            .AddScoped<IOrderStore>(provider => new OrderStore(provider.GetRequiredService<ISession>()))
            .AddScoped<ITransactionStore>(provider => new TransactionStore(provider.GetRequiredService<ISession>(), _clock))
            .AddSingleton(delivery.Object)
            .AddSingleton<IClock>(_clock)
            .AddSingleton<IDistributedLock>(_lock)
            .AddSingleton(shellHost.Object)
            .AddSingleton(new ShellSettings { Name = "Default" })
            .AddSingleton<IStringLocalizer<OrderPaymentSettledTransactionHandler>>(new PassThroughStringLocalizer<OrderPaymentSettledTransactionHandler>())
            .AddScoped<OrderPaymentSettledTransactionHandler>()
            .AddScoped<OrderSettlementRecheck>()
            .BuildServiceProvider();

        shellHost.Setup(host => host.GetScopeAsync(It.IsAny<ShellSettings>())).ReturnsAsync(() => CreateScope(services));

        return services;
    }

    private static ShellScope CreateScope(ServiceProvider services)
        => new(new ShellContext
        {
            Settings = services.GetRequiredService<ShellSettings>(),
            ServiceProvider = services,
            IsActivated = true,
        });

    // One request that pays a balance: it decides, commits, and then runs the work it deferred, as a tenant's scope does.
    private static async Task PayInScopeAsync(ServiceProvider services, string transactionId, SemaphoreSlim writes, Func<Task> beforeCommit)
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await CreateScope(services).UsingServiceScopeAsync(async scope =>
        {
            var transactions = scope.ServiceProvider.GetRequiredService<ITransactionStore>();
            var transaction = await transactions.FindByIdAsync(transactionId, cancellationToken);
            transaction.Status = TransactionStatus.Paid;

            await scope.ServiceProvider.GetRequiredService<OrderPaymentSettledTransactionHandler>()
                .StatusChangedAsync(transaction, TransactionStatus.Outstanding, TransactionStatus.Paid, cancellationToken);
            await beforeCommit();

            await writes.WaitAsync(cancellationToken);

            try
            {
                await transactions.UpdateAsync(transaction, cancellationToken);
                await scope.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(cancellationToken);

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
}
