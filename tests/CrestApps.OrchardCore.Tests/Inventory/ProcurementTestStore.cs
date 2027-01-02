using CrestApps.Core.Services;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Migrations;
using CrestApps.OrchardCore.Numbering;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Modules;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Inventory;

/// <summary>
/// A real SQLite store with the inventory and procurement tables, and the procurement services over one session, for
/// the procurement tests (WP12). The clock is Monday 16 November 2026, noon in New York.
/// </summary>
internal sealed class ProcurementTestStore : IAsyncDisposable
{
    public static readonly DateTime Now = new(2026, 11, 16, 17, 0, 0, DateTimeKind.Utc);

    public static readonly StockActor Buyer = new("user-buyer", "buyer");

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"crestapps-procurement-{Guid.NewGuid():N}.db");
    private long _sequence = 1000;

    public IStore Store { get; private set; }

    public KeyedDistributedLock Locks { get; } = new();

    public static async Task<ProcurementTestStore> CreateAsync(params global::YesSql.Indexes.IIndexProvider[] more)
    {
        var store = new ProcurementTestStore();

        store.Store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={store._path};Pooling=False"));
        store.Store.RegisterIndexes(
            [
                new StockItemIndexProvider(),
                new StockMovementIndexProvider(),
                new StockReservationIndexProvider(),
                new PurchaseOrderIndexProvider(),
                new PurchaseRequisitionIndexProvider(),
                new TrackedUnitIndexProvider(),
                new SupplierPriceListIndexProvider(),
                .. more,
            ],
            InventoryConstants.CollectionName);
        await store.Store.InitializeAsync(TestContext.Current.CancellationToken);
        await store.Store.InitializeCollectionAsync(InventoryConstants.CollectionName, TestContext.Current.CancellationToken);

        await using var session = store.Store.CreateSession();
        var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await new InventoryMigrations(Mock.Of<IContentDefinitionManager>()) { SchemaBuilder = new SchemaBuilder(store.Store.Configuration, transaction) }.CreateAsync();
        await new PurchaseOrderMigrations { SchemaBuilder = new SchemaBuilder(store.Store.Configuration, transaction) }.CreateAsync();
        await new PurchaseRequisitionMigrations { SchemaBuilder = new SchemaBuilder(store.Store.Configuration, transaction) }.CreateAsync();
        await new TrackedUnitMigrations { SchemaBuilder = new SchemaBuilder(store.Store.Configuration, transaction) }.CreateAsync();
        await new SupplierPriceListMigrations { SchemaBuilder = new SchemaBuilder(store.Store.Configuration, transaction) }.CreateAsync();
        await transaction.CommitAsync(TestContext.Current.CancellationToken);

        return store;
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(Store, _path);

        return ValueTask.CompletedTask;
    }

    public static IClock Clock()
    {
        var clock = new Mock<IClock>();
        clock.Setup(value => value.UtcNow).Returns(Now);

        return clock.Object;
    }

    /// <summary>
    /// Gets the services of one unit of work.
    /// </summary>
    public Services Open(ISession session, IEnumerable<IPurchaseRequisitionObserver> observers = null, IEnumerable<IStockIssueObserver> issueObservers = null, ISupplierPriceService prices = null)
    {
        var items = new StockItemStore(session);
        var numberSeries = new Mock<INumberSeries>();
        numberSeries.Setup(series => series.NextAsync(It.IsAny<string>(), It.IsAny<NumberSeriesRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                var next = Interlocked.Increment(ref _sequence);

                return new SeriesNumber(next, $"PR-{next}");
            });

        var requisitions = new PurchaseRequisitionManager(
            new PurchaseRequisitionStore(session),
            [new PurchaseRequisitionHandler(numberSeries.Object, items, Clock(), new PassThroughStringLocalizer<PurchaseRequisitionHandler>())],
            NullLogger<CatalogManager<PurchaseRequisition>>.Instance);
        var orders = new PurchaseOrderStore(session);
        var inventory = new DefaultInventoryService(session, items, new StockMovementStore(session), Clock());
        var service = new PurchaseRequisitionService(requisitions, orders, inventory, items, new InMemoryNumberSequence(), Locks, Clock(), observers ?? [], new PassThroughStringLocalizer<PurchaseRequisitionService>(), prices);

        var unitStore = new TrackedUnitStore(session);
        var units = new TrackedUnitManager(unitStore, [new TrackedUnitHandler(unitStore, Clock(), new PassThroughStringLocalizer<TrackedUnitHandler>())], NullLogger<CatalogManager<TrackedUnit>>.Instance);
        var tracker = new TrackedUnitTracker(unitStore, units, items, Clock(), new PassThroughStringLocalizer<TrackedUnitTracker>());
        var issues = new StockIssueService(inventory, items, [tracker], issueObservers ?? [], new PassThroughStringLocalizer<StockIssueService>());
        var delivery = new PurchaseRequisitionDelivery(requisitions, service, issues, items, Locks, new PassThroughStringLocalizer<PurchaseRequisitionDelivery>());
        var receiver = new PurchaseOrderReceiver(inventory, orders, Clock(), [tracker, new CrestApps.OrchardCore.Inventory.Procurement.RequisitionReceiptHandler(service)]);

        return new Services(session, items, orders, inventory, requisitions, service, unitStore, tracker, issues, delivery, receiver);
    }

    /// <summary>
    /// Adds a stock item, optionally with units on hand at the default location.
    /// </summary>
    public async Task<StockItem> AddItemAsync(string id, string sku, int onHand = 0, StockTracking tracking = StockTracking.None, string preferredSupplier = null, string assetTypeId = null)
    {
        await using var session = Store.CreateSession();
        var item = new StockItem
        {
            ItemId = id,
            ContentItemId = "product-" + id,
            Title = id,
            Sku = sku,
            Tracking = tracking,
            PreferredSupplierAccountId = preferredSupplier,
            AssetTypeId = assetTypeId,
        };

        await new StockItemStore(session).CreateAsync(item, TestContext.Current.CancellationToken);
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);

        if (onHand > 0)
        {
            await using var stock = Store.CreateSession();
            await new DefaultInventoryService(stock, new StockItemStore(stock), new StockMovementStore(stock), Clock())
                .AdjustAsync(id, StockMovementKind.Received, onHand, "Opening stock", Buyer, TestContext.Current.CancellationToken);
            await stock.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        return item;
    }

    /// <summary>
    /// The procurement services of one unit of work.
    /// </summary>
    internal sealed record Services(
        ISession Session,
        StockItemStore Items,
        PurchaseOrderStore Orders,
        DefaultInventoryService Inventory,
        PurchaseRequisitionManager Requisitions,
        PurchaseRequisitionService Service,
        TrackedUnitStore Units,
        TrackedUnitTracker Tracker,
        StockIssueService Issues,
        PurchaseRequisitionDelivery Delivery,
        PurchaseOrderReceiver Receiver);
}
