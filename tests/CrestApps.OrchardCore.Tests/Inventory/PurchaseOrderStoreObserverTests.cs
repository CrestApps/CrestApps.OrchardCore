using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Migrations;
using CrestApps.OrchardCore.Tests.Utilities;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Inventory;

/// <summary>
/// The purchase order store tells its observers of an order added, saved (with the status it had when read) and
/// removed, so the Audit Trail hears every purchase order change (security gap G6).
/// </summary>
public sealed class PurchaseOrderStoreObserverTests : IAsyncLifetime
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"crestapps-po-observers-{Guid.NewGuid():N}.db");
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_path};Pooling=False"));
        _store.RegisterIndexes([new PurchaseOrderIndexProvider()], InventoryConstants.CollectionName);
        await _store.InitializeAsync(TestContext.Current.CancellationToken);
        await _store.InitializeCollectionAsync(InventoryConstants.CollectionName, TestContext.Current.CancellationToken);

        await using var session = _store.CreateSession();
        var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await new PurchaseOrderMigrations { SchemaBuilder = new SchemaBuilder(_store.Configuration, transaction) }.CreateAsync();
        await transaction.CommitAsync(TestContext.Current.CancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _path);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task AddingSavingAndRemovingAnOrder_TellsTheObservers_WithTheStatusItHadWhenRead()
    {
        var observer = new RecordingObserver();

        await using (var session = _store.CreateSession())
        {
            await new PurchaseOrderStore(session, [observer]).CreateAsync(new PurchaseOrder { ItemId = "po-1", Number = "PO-1", Status = PurchaseOrderStatus.Draft }, TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using (var session = _store.CreateSession())
        {
            var store = new PurchaseOrderStore(session, [observer]);
            var order = await store.FindByIdAsync("po-1", TestContext.Current.CancellationToken);
            order.Status = PurchaseOrderStatus.Ordered;
            await store.UpdateAsync(order, TestContext.Current.CancellationToken);
            order.Supplier = "Contoso";
            await store.UpdateAsync(order, TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using (var session = _store.CreateSession())
        {
            var store = new PurchaseOrderStore(session, [observer]);
            await store.DeleteAsync(await store.FindByIdAsync("po-1", TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal(["Created Draft", "Updated Draft->Ordered", "Updated Ordered->Ordered", "Deleted Ordered"], observer.Events);
    }

    private sealed class RecordingObserver : IPurchaseOrderObserver
    {
        public List<string> Events { get; } = [];

        public Task CreatedAsync(PurchaseOrder order, CancellationToken cancellationToken = default)
        {
            Events.Add($"Created {order.Status}");

            return Task.CompletedTask;
        }

        public Task UpdatedAsync(PurchaseOrder order, PurchaseOrderStatus? previous, CancellationToken cancellationToken = default)
        {
            Events.Add($"Updated {previous}->{order.Status}");

            return Task.CompletedTask;
        }

        public Task DeletedAsync(PurchaseOrder order, CancellationToken cancellationToken = default)
        {
            Events.Add($"Deleted {order.Status}");

            return Task.CompletedTask;
        }
    }
}
