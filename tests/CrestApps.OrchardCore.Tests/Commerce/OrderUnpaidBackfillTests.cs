using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Indexes;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Orders.Migrations;
using CrestApps.OrchardCore.Tests.Checkout;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.YesSql.Core.Migrations;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.Logging;
using YesSql;
using YesSql.Indexes;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Commerce;

/// <summary>
/// The step that indexes the unpaid orders again (<see cref="UnpaidOrderBudgetsStep"/>), and the index backfill it is built
/// on, while live traffic saves the same orders. The orders are in a real SQLite store; a second session saves an order
/// after the backfill read it and before the backfill commits it.
/// </summary>
public sealed class OrderUnpaidBackfillTests : IAsyncLifetime
{
    private static readonly DateTime _heldUtc = new(2026, 11, 2, 9, 0, 0, DateTimeKind.Utc);

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"crestapps-order-backfill-{Guid.NewGuid():N}.db");
    private readonly ConcurrentSaveIndexProvider _hook = new();
    private readonly RecordingLogger<UnpaidOrderBudgetsStep> _log = new();
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_path};Pooling=False"));
        _store.RegisterIndexes([new OrderIndexProvider(), _hook], OrderConstants.CollectionName);

        await _store.InitializeAsync(cancellationToken);
        await _store.InitializeCollectionAsync(OrderConstants.CollectionName, cancellationToken);

        await using var session = _store.CreateSession();
        var transaction = await session.BeginTransactionAsync(cancellationToken);
        var schemaBuilder = new SchemaBuilder(_store.Configuration, transaction);

        await new OrderMigrations(steps: null) { SchemaBuilder = schemaBuilder }.CreateAsync();
        await schemaBuilder.CreateMapIndexTableAsync<ConcurrentSaveIndex>(table => table
            .Column<string>("ItemId", column => column.WithLength(26)),
            collection: OrderConstants.CollectionName);
        await transaction.CommitAsync(cancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _path);

        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// K2: the backfill saved its copy of each order without a version check, so an order a payment webhook saved as
    /// Paid after the backfill read it went back to Awaiting payment. The order now stays Paid, in its document and its
    /// index.
    /// </summary>
    [Fact]
    public async Task AnOrderPaidAfterTheBackfillReadIt_StaysPaid()
    {
        // Arrange
        await AddAsync("order-1", OrderStatus.AwaitingPayment);
        await AddAsync("order-2", OrderStatus.AwaitingPayment);

        // The webhook saves order-1 as Paid while the backfill saves the copy it read.
        _hook.Arm("order-1", () => PayAsync("order-1"));

        await ResumableStepKit.ClearAsync<OrderIndex>(_store, OrderConstants.CollectionName, nameof(OrderIndex.BudgetCommittedUtc));

        // Act
        await RunToEndAsync();

        // Assert
        Assert.True(_hook.Fired);

        await using var check = _store.CreateSession();
        var order = await new OrderStore(check).FindByIdAsync("order-1", TestContext.Current.CancellationToken);

        Assert.Equal(OrderStatus.Paid, order.Status);
        Assert.Equal(_heldUtc.AddDays(1), order.PaidUtc);
        Assert.Equal(OrderStatus.Paid, (await check.QueryIndex<OrderIndex>(index => index.ItemId == "order-1", OrderConstants.CollectionName).FirstOrDefaultAsync(TestContext.Current.CancellationToken)).Status);
    }

    /// <summary>
    /// K7: the backfill paged with <c>Skip</c> over the unpaid orders, so an order paid while a page was saved moved the
    /// next page forward by one, and the first order of that page was never indexed again. It now pages by key, so every
    /// order still unpaid is indexed.
    /// </summary>
    [Fact]
    public async Task AnOrderPaidBetweenPages_DoesNotMakeTheBackfillSkipTheNextOne()
    {
        // Arrange
        string[] itemIds = ["order-1", "order-2", "order-3", "order-4", "order-5"];

        foreach (var itemId in itemIds)
        {
            await AddAsync(itemId, OrderStatus.AwaitingPayment);
        }

        await ResumableStepKit.ClearAsync<OrderIndex>(_store, OrderConstants.CollectionName, nameof(OrderIndex.BudgetCommittedUtc));

        // order-1 is paid while the first page (order-1 and order-2) is saved, so it leaves the unpaid orders.
        _hook.Arm("order-2", () => PayAsync("order-1"));

        // Act
        await using (var session = _store.CreateSession())
        {
            await CatalogIndexBackfill.ReindexAsync<Order, OrderIndex>(
                session,
                OrderConstants.CollectionName,
                pageSize: 2,
                filter: index => index.Status == OrderStatus.Draft || index.Status == OrderStatus.AwaitingPayment);
        }

        // Assert
        Assert.True(_hook.Fired);

        Assert.Equal(itemIds, await IndexedAsync());
    }

    /// <summary>
    /// Issue #1802: the work ran in a deferred task, which a restart lost for good.
    /// </summary>
    [Fact]
    public async Task ARunStoppedPartWay_GoesOnFromItsCursor()
    {
        // Arrange
        await AddUnpaidAsync(5);
        await using var session = _store.CreateSession();
        var document = new ResumableStepsDocument { Pending = { [UnpaidOrderBudgetsStep.StepName] = new ResumableStepContext() } };

        // Act: the site stops after the first pass, and one of its orders loses its date again.
        var pending = await ResumableStepKit.PassAsync(document, Step(session));
        var afterFirst = await IndexedAsync();

        await ResumableStepKit.ClearAsync<OrderIndex>(_store, OrderConstants.CollectionName, nameof(OrderIndex.BudgetCommittedUtc), "order-1");

        while (await ResumableStepKit.PassAsync(document, Step(session)))
        {
        }

        // Assert: the next passes start after them.
        Assert.True(pending);
        Assert.Equal(["order-1", "order-2"], afterFirst);
        Assert.Equal(["order-2", "order-3", "order-4", "order-5"], await IndexedAsync());
    }

    [Fact]
    public async Task ASecondFullRun_ChangesNothing()
    {
        // Arrange: an order that committed nothing, or whose approval was rejected, has no date to fill in and is never saved.
        await AddUnpaidAsync(3);
        await AddAsync("order-4", OrderStatus.Draft, held: false);
        await AddAsync("order-5", OrderStatus.Draft, held: false, new OrderApproval { Status = OrderApprovalStatus.Rejected, RequestedUtc = _heldUtc });
        var uncommitted = (await ResumableStepKit.SnapshotAsync(_store, OrderConstants.CollectionName)).TakeLast(2);
        await RunToEndAsync();
        var before = await ResumableStepKit.SnapshotAsync(_store, OrderConstants.CollectionName);

        // Act
        await RunToEndAsync();

        // Assert
        Assert.Equal(["order-1", "order-2", "order-3"], await IndexedAsync());
        Assert.Equal(before, await ResumableStepKit.SnapshotAsync(_store, OrderConstants.CollectionName));
        Assert.Equal(uncommitted, before.TakeLast(2));
    }

    [Fact]
    public async Task AnOrderThatCannotBeRead_IsSkippedAndLogged()
    {
        // Arrange
        await AddUnpaidAsync(4);
        await ResumableStepKit.CorruptAsync<OrderIndex>(_store, OrderConstants.CollectionName, "order-2");

        // Act
        await RunToEndAsync();

        // Assert
        Assert.Equal(["order-1", "order-3", "order-4"], await IndexedAsync());
        Assert.Contains("order-2", Assert.Single(_log.At(LogLevel.Warning)), StringComparison.Ordinal);
    }

    /// <summary>
    /// The orders an upgraded site has not indexed again yet have no date in the index. While the step is pending they are
    /// read as well, for the caller to look at the order itself; once it is done, only the ones that match are.
    /// </summary>
    [Fact]
    public async Task OrdersTheStepStillHasToIndex_AreReadWithTheOnesThatMatch()
    {
        // Arrange
        await AddUnpaidAsync(3);
        await AddAsync("order-4", OrderStatus.Draft, held: false);
        var document = new ResumableStepsDocument { Pending = { [UnpaidOrderBudgetsStep.StepName] = new ResumableStepContext() } };
        await using var session = _store.CreateSession();
        await ResumableStepKit.PassAsync(document, Step(session));

        // Act
        var whilePending = await CommittedSinceAsync(document, _heldUtc);
        var laterWhilePending = await CommittedSinceAsync(document, _heldUtc.AddDays(1));

        while (await ResumableStepKit.PassAsync(document, Step(session)))
        {
        }

        var afterwards = await CommittedSinceAsync(document, _heldUtc);

        // Assert
        Assert.Equal(["order-1", "order-2", "order-3", "order-4"], whilePending);
        Assert.Equal(["order-3", "order-4"], laterWhilePending);
        Assert.Equal(["order-1", "order-2", "order-3"], afterwards);
    }

    private async Task<string[]> CommittedSinceAsync(ResumableStepsDocument steps, DateTime sinceUtc)
    {
        await using var session = _store.CreateSession();
        var (_, orders) = await new OrderStore(session, steps: CheckoutMigrationTestHelper.Steps(steps))
            .PageAsync(new OrderQuery { BudgetCommittedOnOrAfter = sinceUtc }, 0, 10, TestContext.Current.CancellationToken);

        return [.. orders.Select(order => order.ItemId).Order(StringComparer.Ordinal)];
    }

    private UnpaidOrderBudgetsStep Step(ISession session)
        => new(session, _log) { BatchSize = 2 };

    private async Task RunToEndAsync()
    {
        await using var session = _store.CreateSession();

        await ResumableStepKit.RunToEndAsync(Step(session));
    }

    // Unpaid orders with a hold, indexed as they were before the index had the budget column.
    private async Task AddUnpaidAsync(int orders)
    {
        for (var number = 1; number <= orders; number++)
        {
            await AddAsync($"order-{number}", OrderStatus.AwaitingPayment);
        }

        await ResumableStepKit.ClearAsync<OrderIndex>(_store, OrderConstants.CollectionName, nameof(OrderIndex.BudgetCommittedUtc));
    }

    private async Task<string[]> IndexedAsync()
    {
        await using var session = _store.CreateSession();

        return [.. (await session.QueryIndex<OrderIndex>(index => index.BudgetCommittedUtc != null, OrderConstants.CollectionName).ListAsync(TestContext.Current.CancellationToken))
            .Select(index => index.ItemId)
            .Order(StringComparer.Ordinal)];
    }

    private async Task AddAsync(string itemId, OrderStatus status, bool held = true, OrderApproval approval = null)
    {
        await using var session = _store.CreateSession();
        await new OrderStore(session).CreateAsync(new Order
        {
            ItemId = itemId,
            Status = status,
            Currency = "USD",
            Subtotal = 30m,
            CreatedUtc = _heldUtc.AddDays(-1),
            BudgetHold = held ? new OrderBudgetHold { Amount = 30m, Currency = "USD", HeldUtc = _heldUtc } : null,
            Approval = approval,
        }, TestContext.Current.CancellationToken);
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    // What a payment webhook does: reads the order in a session of its own, saves it as Paid with the store's version
    // check, and commits.
    private async Task PayAsync(string itemId)
    {
        await using var session = _store.CreateSession();
        var orders = new OrderStore(session);
        var order = await orders.FindByIdAsync(itemId, TestContext.Current.CancellationToken);

        order.Status = OrderStatus.Paid;
        order.PaidUtc = _heldUtc.AddDays(1);
        await orders.UpdateAsync(order, TestContext.Current.CancellationToken);
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    // An index whose map, once armed, runs a save of another session the first time an unpaid order is mapped: YesSql maps
    // a session's records when it saves its changes, after the records were read and before the session's transaction
    // begins, so that save lands between the backfill's read and its commit.
    private sealed class ConcurrentSaveIndexProvider : IndexProvider<Order>
    {
        private string _itemId;
        private Func<Task> _save;

        public ConcurrentSaveIndexProvider()
        {
            CollectionName = OrderConstants.CollectionName;
        }

        public bool Fired { get; private set; }

        public void Arm(string itemId, Func<Task> save)
        {
            _itemId = itemId;
            _save = save;
        }

        public override void Describe(DescribeContext<Order> context)
            => context
                .For<ConcurrentSaveIndex>()
                .Map(order =>
                {
                    if (!Fired && _save is not null && order.ItemId == _itemId && order.Status != OrderStatus.Paid)
                    {
                        Fired = true;
                        Task.Run(_save).GetAwaiter().GetResult();
                    }

                    return new ConcurrentSaveIndex { ItemId = order.ItemId };
                });
    }

    private sealed class ConcurrentSaveIndex : MapIndex
    {
        public string ItemId { get; set; }
    }
}
