using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Migrations;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Tests.Utilities;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Modules;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Inventory;

/// <summary>
/// Stock is a ledger: every change is a movement, the units on hand are the sum of the movements, and a product's
/// stock items follow its variants.
/// </summary>
public sealed class InventoryStockTests : IAsyncLifetime
{
    private static readonly DateTime _now = new(2026, 10, 17, 12, 0, 0, DateTimeKind.Utc);
    private static readonly StockActor _admin = new("user-1", "admin");

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"crestapps-inventory-{Guid.NewGuid():N}.db");
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_path};Pooling=False"));
        _store.RegisterIndexes([new StockItemIndexProvider(), new StockMovementIndexProvider(), new StockReservationIndexProvider()], InventoryConstants.CollectionName);
        await _store.InitializeAsync(TestContext.Current.CancellationToken);
        await _store.InitializeCollectionAsync(InventoryConstants.CollectionName, TestContext.Current.CancellationToken);

        await using var session = _store.CreateSession();
        var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await new InventoryMigrations(Mock.Of<IContentDefinitionManager>()) { SchemaBuilder = new SchemaBuilder(_store.Configuration, transaction) }.CreateAsync();
        await transaction.CommitAsync(TestContext.Current.CancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _path);

        return ValueTask.CompletedTask;
    }

    private static IClock Clock(DateTime? now = null)
    {
        var clock = new Mock<IClock>();
        clock.Setup(value => value.UtcNow).Returns(now ?? _now);

        return clock.Object;
    }

    private static DefaultInventoryService CreateService(ISession session, IClock clock = null)
        => new(session, new StockItemStore(session), new StockMovementStore(session), clock ?? Clock());

    // One unit of work, committed, as a request or a checkout would.
    private Task<T> InSessionAsync<T>(Func<DefaultInventoryService, Task<T>> work)
        => InSessionAsync((service, _) => work(service));

    private async Task<T> InSessionAsync<T>(Func<DefaultInventoryService, ISession, Task<T>> work)
    {
        await using var session = _store.CreateSession();
        var result = await work(CreateService(session), session);
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);

        return result;
    }

    private async Task<string> AddItemAsync(string contentItemId = "mug", string variantId = null, int threshold = 5, string title = "Mug", string sku = "MUG")
    {
        await using var session = _store.CreateSession();
        var item = new StockItem
        {
            ItemId = contentItemId + "-" + (variantId ?? "item"),
            ContentItemId = contentItemId,
            VariantId = variantId,
            Title = title,
            Sku = sku,
            LowStockThreshold = threshold,
        };

        await new StockItemStore(session).CreateAsync(item, TestContext.Current.CancellationToken);
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);

        return item.ItemId;
    }

    [Fact]
    public async Task ReceivingCountingAndAdjusting_AreEachAMovement_AndTheHistoryExplainsTheCount()
    {
        var itemId = await AddItemAsync();

        Assert.True((await InSessionAsync(service => service.AdjustAsync(itemId, StockMovementKind.Received, 10, "Delivery 42", _admin, TestContext.Current.CancellationToken))).Succeeded);

        var counted = await InSessionAsync(service => service.SetCountAsync(itemId, 9, "Shelf count", _admin, TestContext.Current.CancellationToken));
        Assert.Equal(-1, counted.Movement.Quantity);
        Assert.Equal(9, counted.Item.OnHand);

        var damaged = await InSessionAsync(service => service.AdjustAsync(itemId, StockMovementKind.Adjusted, -2, "Damaged", _admin, TestContext.Current.CancellationToken));
        Assert.Equal(7, damaged.Item.OnHand);

        await using (var session = _store.CreateSession())
        {
            var item = await new StockItemStore(session).FindByIdAsync(itemId, TestContext.Current.CancellationToken);
            var (count, movements) = await new StockMovementStore(session).PageAsync(itemId, 0, 10, TestContext.Current.CancellationToken);

            Assert.Equal(7, item.OnHand);
            Assert.Equal(3, count);

            // Newest first, each saying what was on hand after it, who made it and why.
            Assert.Equal([StockMovementKind.Adjusted, StockMovementKind.Counted, StockMovementKind.Received], movements.Select(movement => movement.Kind));
            Assert.Equal([7, 9, 10], movements.Select(movement => movement.OnHandAfter));
            Assert.All(movements, movement => Assert.Equal("admin", movement.ActorName));
            Assert.Equal("Damaged", movements[0].Reason);
        }
    }

    [Fact]
    public async Task TheCountOnHand_CanBeRebuiltFromTheHistory()
    {
        var itemId = await AddItemAsync();

        await InSessionAsync(service => service.AdjustAsync(itemId, StockMovementKind.Received, 10, null, _admin, TestContext.Current.CancellationToken));
        await InSessionAsync(service => service.AdjustAsync(itemId, StockMovementKind.Adjusted, -3, null, _admin, TestContext.Current.CancellationToken));

        // Something wrote a wrong count without a movement.
        await using (var session = _store.CreateSession())
        {
            var store = new StockItemStore(session);
            var item = await store.FindByIdAsync(itemId, TestContext.Current.CancellationToken);
            item.OnHand = 99;
            await store.UpdateAsync(item, TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var rebuilt = await InSessionAsync(service => service.RebuildAsync(itemId, TestContext.Current.CancellationToken));

        Assert.Equal(7, rebuilt.Item.OnHand);
    }

    [Theory]
    [InlineData(StockMovementKind.Received, 0)]
    [InlineData(StockMovementKind.Received, -5)]
    [InlineData(StockMovementKind.Adjusted, 0)]
    [InlineData(StockMovementKind.Sold, 1)]
    public async Task AnAdjustmentThatChangesNothingOrIsNotAnAdjustment_IsRefused(StockMovementKind kind, int quantity)
    {
        var itemId = await AddItemAsync();

        var result = await InSessionAsync(service => service.AdjustAsync(itemId, kind, quantity, null, _admin, TestContext.Current.CancellationToken));

        Assert.Equal(StockChangeError.InvalidQuantity, result.Error);
    }

    [Fact]
    public async Task ANegativeCount_AndAMissingItem_AreRefused()
    {
        var itemId = await AddItemAsync();

        Assert.Equal(StockChangeError.InvalidQuantity, (await InSessionAsync(service => service.SetCountAsync(itemId, -1, null, _admin, TestContext.Current.CancellationToken))).Error);
        Assert.Equal(StockChangeError.NotFound, (await InSessionAsync(service => service.SetCountAsync("missing", 3, null, _admin, TestContext.Current.CancellationToken))).Error);
    }

    [Fact]
    public async Task TwoCheckoutsHoldingTheLastUnitAtTheSameMoment_OnlyTheFirstToCommitKeepsIt()
    {
        var itemId = await AddItemAsync();
        await InSessionAsync(service => service.SetCountAsync(itemId, 1, null, _admin, TestContext.Current.CancellationToken));

        // Both read the item before either commits.
        await using var first = _store.CreateSession();
        await using var second = _store.CreateSession();
        Assert.True((await CreateService(first).ReserveAsync("order-a", [new StockRequest("mug", null, 1)], _now.AddMinutes(60), TestContext.Current.CancellationToken)).Succeeded);
        Assert.True((await CreateService(second).ReserveAsync("order-b", [new StockRequest("mug", null, 1)], _now.AddMinutes(60), TestContext.Current.CancellationToken)).Succeeded);

        await first.SaveChangesAsync(TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<ConcurrencyException>(() => second.SaveChangesAsync(TestContext.Current.CancellationToken));

        var item = await FindAsync(itemId);
        Assert.Equal(1, item.Reserved);
        Assert.Equal(0, item.Available);
    }

    [Fact]
    public async Task TheList_FiltersLowOutAndBackordered_AndFindsBySkuOrTitle()
    {
        var low = await AddItemAsync("mug", threshold: 5, title: "Mug", sku: "MUG-1");
        var plenty = await AddItemAsync("lamp", threshold: 5, title: "Lamp", sku: "LAMP-1");
        var gone = await AddItemAsync("vase", threshold: 5, title: "Vase", sku: "VASE BLUE 1");
        var backordered = await AddItemAsync("bowl", threshold: 5, title: "Bowl", sku: "BOWL-1");

        await InSessionAsync(service => service.SetCountAsync(low, 3, null, _admin, TestContext.Current.CancellationToken));
        await InSessionAsync(service => service.SetCountAsync(plenty, 40, null, _admin, TestContext.Current.CancellationToken));
        await InSessionAsync(service => service.SetCountAsync(gone, 0, null, _admin, TestContext.Current.CancellationToken));
        await InSessionAsync(service => service.AdjustAsync(backordered, StockMovementKind.Adjusted, -2, null, _admin, TestContext.Current.CancellationToken));

        await using (var session = _store.CreateSession())
        {
            var store = new StockItemStore(session);

            async Task<string[]> Ids(StockItemQuery query)
                => (await store.PageAsync(query, 0, 50, TestContext.Current.CancellationToken)).Items.Select(item => item.ItemId).ToArray();

            // The fewest available first.
            Assert.Equal([backordered, gone, low, plenty], await Ids(new StockItemQuery()));
            Assert.Equal([backordered, gone, low], await Ids(new StockItemQuery { Filter = StockItemFilter.Low }));
            Assert.Equal([backordered, gone], await Ids(new StockItemQuery { Filter = StockItemFilter.Out }));
            Assert.Equal([backordered], await Ids(new StockItemQuery { Filter = StockItemFilter.Backordered }));
            Assert.Equal([plenty], await Ids(new StockItemQuery { Search = "lamp" }));
            Assert.Equal([low], await Ids(new StockItemQuery { Search = "mug-" }));
            Assert.Equal([gone], await Ids(new StockItemQuery { Search = "vase blue" }));
            Assert.Empty(await Ids(new StockItemQuery { Search = "vase red" }));
        }
    }

    [Fact]
    public async Task AProductsStockItems_FollowItsVariants_AndRemovedOnesAreArchived()
    {
        var settings = new InventorySettings { DefaultLowStockThreshold = 4 };
        var shirt = CreateShirt(("red", "Red", "SHIRT-RED"), ("blue", "Blue", null));

        await SyncAsync(shirt, settings);

        var items = await ListAsync("shirt");
        Assert.Equal(2, items.Count);

        var red = items.Single(item => item.VariantId == "red");
        Assert.Equal("Shirt (Red)", red.Title);
        Assert.Equal("SHIRT-RED", red.Sku);
        Assert.Equal(4, red.LowStockThreshold);

        // A variant without its own SKU is found by the product's.
        Assert.Equal("SHIRT", items.Single(item => item.VariantId == "blue").Sku);

        // Blue goes; its stock item is archived with its history, not deleted.
        await SyncAsync(CreateShirt(("red", "Red", "SHIRT-RED")), settings);

        items = await ListAsync("shirt");
        Assert.True(items.Single(item => item.VariantId == "blue").Archived);
        Assert.False(items.Single(item => item.VariantId == "red").Archived);

        // Blue comes back: the same stock item, counted again.
        await SyncAsync(shirt, settings);
        Assert.Equal(2, (await ListAsync("shirt")).Count(item => !item.Archived));
    }

    [Fact]
    public async Task AProductWithoutVariants_HasOneStockItem_AndStopsBeingCountedWhenTrackingIsOff()
    {
        var mug = new ContentItem { ContentType = "Product", ContentItemId = "mug", DisplayText = "Mug" };
        mug.Apply(nameof(ProductPart), new ProductPart { Sku = "MUG" });
        mug.Apply(nameof(InventoryPart), new InventoryPart { LowStockThreshold = 2, AllowBackorder = true });

        await SyncAsync(mug, new InventorySettings());

        var item = Assert.Single(await ListAsync("mug"));
        Assert.Null(item.VariantId);
        Assert.Equal(2, item.LowStockThreshold);
        Assert.True(item.AllowBackorder);

        mug.Apply(nameof(InventoryPart), new InventoryPart { TrackInventory = false });
        await SyncAsync(mug, new InventorySettings());

        Assert.True(Assert.Single(await ListAsync("mug")).Archived);
    }

    [Fact]
    public async Task AProductSavedBeforeItsTypeHadThePart_IsCountedWithTheDefaults_AndAGoneProductIsArchived()
    {
        var mug = new ContentItem { ContentType = "Product", ContentItemId = "mug", DisplayText = "Mug" };
        mug.Apply(nameof(ProductPart), new ProductPart { Sku = "MUG" });

        await SyncAsync(mug, new InventorySettings { DefaultLowStockThreshold = 7 });

        Assert.Equal(7, Assert.Single(await ListAsync("mug")).LowStockThreshold);

        await using (var session = _store.CreateSession())
        {
            await new InventoryProductSynchronizer(new StockItemStore(session), Clock()).SyncAsync("mug", product: null, typeHasInventory: true, new InventorySettings(), TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        Assert.True(Assert.Single(await ListAsync("mug")).Archived);
    }

    [Fact]
    public async Task TwoBuyersRacingForTheLastUnit_OneHoldsIt_AndTheOtherIsToldItSoldOut()
    {
        var itemId = await AddItemAsync();
        await StockedServiceAsync(itemId, 1);
        var expires = _now.AddMinutes(60);

        var first = await InSessionAsync(service => service.ReserveAsync("order-a", [new StockRequest("mug", null, 1)], expires, TestContext.Current.CancellationToken));
        var second = await InSessionAsync(service => service.ReserveAsync("order-b", [new StockRequest("mug", null, 1)], expires, TestContext.Current.CancellationToken));

        Assert.True(first.Succeeded);
        var shortage = Assert.Single(second.Shortages);
        Assert.Equal(0, shortage.Available);
        Assert.Equal("Mug", shortage.Item.Title);

        var item = await FindAsync(itemId);
        Assert.Equal(1, item.OnHand);
        Assert.Equal(1, item.Reserved);
        Assert.Equal(0, item.Available);
    }

    [Fact]
    public async Task AnOrderShortOfOneItem_HoldsNothing()
    {
        var mug = await AddItemAsync("mug");
        var lamp = await AddItemAsync("lamp", title: "Lamp", sku: "LAMP");
        await StockedServiceAsync(mug, 5);
        await InSessionAsync(service => service.SetCountAsync(lamp, 1, null, _admin, TestContext.Current.CancellationToken));

        var result = await InSessionAsync(service => service.ReserveAsync("order-a", [new StockRequest("mug", null, 2), new StockRequest("lamp", null, 3)], _now.AddMinutes(60), TestContext.Current.CancellationToken));

        Assert.False(result.Succeeded);
        Assert.Equal(1, Assert.Single(result.Shortages).Available);
        Assert.Equal(0, (await FindAsync(mug)).Reserved);
        Assert.Equal(0, (await FindAsync(lamp)).Reserved);
    }

    [Fact]
    public async Task BackordersAndUncountedProducts_AreNeverShort()
    {
        var itemId = await AddItemAsync();

        await using (var session = _store.CreateSession())
        {
            var store = new StockItemStore(session);
            var item = await store.FindByIdAsync(itemId, TestContext.Current.CancellationToken);
            item.AllowBackorder = true;
            await store.UpdateAsync(item, TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var result = await InSessionAsync(service => service.ReserveAsync("order-a", [new StockRequest("mug", null, 4), new StockRequest("not-counted", null, 9)], _now.AddMinutes(60), TestContext.Current.CancellationToken));

        Assert.True(result.Succeeded);
        Assert.Equal(-4, (await FindAsync(itemId)).Available);
    }

    [Fact]
    public async Task PayingSellsWhatWasHeld_Once()
    {
        var itemId = await AddItemAsync();
        await StockedServiceAsync(itemId, 5);
        await InSessionAsync(service => service.ReserveAsync("order-a", [new StockRequest("mug", null, 2)], _now.AddMinutes(60), TestContext.Current.CancellationToken));

        await InSessionAsync(service => service.CommitAsync("order-a", [new StockRequest("mug", null, 2)], TestContext.Current.CancellationToken));
        await InSessionAsync(service => service.CommitAsync("order-a", [new StockRequest("mug", null, 2)], TestContext.Current.CancellationToken));

        var item = await FindAsync(itemId);
        Assert.Equal(3, item.OnHand);
        Assert.Equal(0, item.Reserved);

        var movements = await MovementsAsync(itemId);
        var sold = Assert.Single(movements, movement => movement.Kind == StockMovementKind.Sold);
        Assert.Equal(-2, sold.Quantity);
        Assert.Equal("order-a", sold.OrderId);
        Assert.Equal(3, sold.OnHandAfter);
    }

    [Fact]
    public async Task ARefundedOrder_PutsWhatItSoldBackInStock_Once()
    {
        var itemId = await AddItemAsync();
        await StockedServiceAsync(itemId, 5);
        await InSessionAsync(service => service.ReserveAsync("order-a", [new StockRequest("mug", null, 2)], _now.AddMinutes(60), TestContext.Current.CancellationToken));
        await InSessionAsync(service => service.CommitAsync("order-a", [new StockRequest("mug", null, 2)], TestContext.Current.CancellationToken));

        var first = await InSessionAsync(service => service.RestockAsync("order-a", "Order 261018-ABC was refunded.", _admin, TestContext.Current.CancellationToken));
        var second = await InSessionAsync(service => service.RestockAsync("order-a", "Again", _admin, TestContext.Current.CancellationToken));

        Assert.Equal(2, first);
        Assert.Equal(0, second);
        Assert.Equal(5, (await FindAsync(itemId)).OnHand);

        var returned = Assert.Single(await MovementsAsync(itemId), movement => movement.Kind == StockMovementKind.Returned);
        Assert.Equal(2, returned.Quantity);
        Assert.Equal("order-a", returned.OrderId);
        Assert.Equal("admin", returned.ActorName);
    }

    [Fact]
    public async Task AnOrderPaidAfterItsHoldEnded_IsSoldAnyway_Once()
    {
        var itemId = await AddItemAsync();
        await StockedServiceAsync(itemId, 1);
        await InSessionAsync(service => service.ReserveAsync("order-a", [new StockRequest("mug", null, 1)], _now.AddMinutes(60), TestContext.Current.CancellationToken));
        await InSessionAsync(service => service.ReleaseAsync("order-a", "replaced", TestContext.Current.CancellationToken));

        // Someone else bought the unit meanwhile.
        await InSessionAsync(service => service.ReserveAsync("order-b", [new StockRequest("mug", null, 1)], _now.AddMinutes(60), TestContext.Current.CancellationToken));
        await InSessionAsync(service => service.CommitAsync("order-b", [new StockRequest("mug", null, 1)], TestContext.Current.CancellationToken));

        var first = await InSessionAsync(service => service.CommitAsync("order-a", [new StockRequest("mug", null, 1)], TestContext.Current.CancellationToken));
        var again = await InSessionAsync(service => service.CommitAsync("order-a", [new StockRequest("mug", null, 1)], TestContext.Current.CancellationToken));

        var item = await FindAsync(itemId);
        Assert.Equal(-1, item.OnHand);
        Assert.Equal(0, item.Reserved);
        Assert.Equal(2, (await MovementsAsync(itemId)).Count(movement => movement.Kind == StockMovementKind.Sold));

        // Sold over what was left, so staff are told; selling it again reports nothing more.
        var shortage = Assert.Single(first.Shortages);
        Assert.Equal(1, shortage.Requested);
        Assert.Equal(0, shortage.Available);
        Assert.Empty(again.Shortages);
    }

    [Fact]
    public async Task AnOrderPaidAfterItsHoldEnded_WithUnitsStillThere_IsNotOversold()
    {
        var itemId = await AddItemAsync();
        await StockedServiceAsync(itemId, 3);
        await InSessionAsync(service => service.ReserveAsync("order-a", [new StockRequest("mug", null, 1)], _now.AddMinutes(60), TestContext.Current.CancellationToken));
        await InSessionAsync(service => service.ReleaseAsync("order-a", "expired", TestContext.Current.CancellationToken));

        var result = await InSessionAsync(service => service.CommitAsync("order-a", [new StockRequest("mug", null, 1)], TestContext.Current.CancellationToken));

        Assert.Empty(result.Shortages);
        Assert.Equal(2, (await FindAsync(itemId)).OnHand);
    }

    [Fact]
    public async Task RenewingHolds_KeepsAHoldOnTime_ForThePayment()
    {
        var itemId = await AddItemAsync();
        await StockedServiceAsync(itemId, 5);
        await InSessionAsync(service => service.ReserveAsync("order-a", [new StockRequest("mug", null, 2)], _now.AddMinutes(1), TestContext.Current.CancellationToken));

        var result = await InSessionAsync(service => service.RenewHoldsAsync("order-a", [new StockRequest("mug", null, 2)], _now.AddMinutes(60), TestContext.Current.CancellationToken));
        await using var session = _store.CreateSession();
        var holds = await session.Query<StockReservation, StockReservationIndex>(index => index.OrderId == "order-a", InventoryConstants.CollectionName).ListAsync(TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded);
        var hold = Assert.Single(holds);
        Assert.Equal((StockReservationStatus.Held, _now.AddMinutes(60)), (hold.Status, hold.ExpiresUtc));
        Assert.Equal(2, (await FindAsync(itemId)).Reserved);
    }

    [Fact]
    public async Task RenewingHolds_HoldsAgainAHoldPastItsTime_WhenTheUnitsAreStillThere()
    {
        var itemId = await AddItemAsync();
        await StockedServiceAsync(itemId, 5);
        await InSessionAsync(service => service.ReserveAsync("order-a", [new StockRequest("mug", null, 2)], _now.AddMinutes(-1), TestContext.Current.CancellationToken));

        var result = await InSessionAsync(service => service.RenewHoldsAsync("order-a", [new StockRequest("mug", null, 2)], _now.AddMinutes(60), TestContext.Current.CancellationToken));
        var released = await InSessionAsync(service => service.ReleaseExpiredAsync(100, TestContext.Current.CancellationToken));

        Assert.True(result.Succeeded);
        Assert.Equal(0, released);
        Assert.Equal(2, (await FindAsync(itemId)).Reserved);
    }

    [Fact]
    public async Task RenewingHolds_RefusesAHoldPastItsTime_WhenItsUnitsWereTakenAwayMeanwhile()
    {
        // The hold ran out but wasn't swept yet, and the last unit was sold in the shop.
        var itemId = await AddItemAsync();
        await StockedServiceAsync(itemId, 1);
        await InSessionAsync(service => service.ReserveAsync("order-a", [new StockRequest("mug", null, 1)], _now.AddMinutes(-1), TestContext.Current.CancellationToken));
        await InSessionAsync(service => service.AdjustAsync(itemId, StockMovementKind.Adjusted, -1, "Sold in the shop", _admin, TestContext.Current.CancellationToken));

        var result = await InSessionAsync(service => service.RenewHoldsAsync("order-a", [new StockRequest("mug", null, 1)], _now.AddMinutes(60), TestContext.Current.CancellationToken));

        var shortage = Assert.Single(result.Shortages);
        Assert.Equal(0, shortage.Available);
        Assert.Equal(0, (await FindAsync(itemId)).Reserved);
    }

    [Fact]
    public async Task RenewingHolds_HoldsAgainWhatWasLetGo_WhenTheUnitsAreStillThere()
    {
        var itemId = await AddItemAsync();
        await StockedServiceAsync(itemId, 5);
        await InSessionAsync(service => service.ReserveAsync("order-a", [new StockRequest("mug", null, 2)], _now.AddMinutes(60), TestContext.Current.CancellationToken));
        await InSessionAsync(service => service.ReleaseAsync("order-a", "expired", TestContext.Current.CancellationToken));

        var result = await InSessionAsync(service => service.RenewHoldsAsync("order-a", [new StockRequest("mug", null, 2)], _now.AddMinutes(60), TestContext.Current.CancellationToken));

        Assert.True(result.Succeeded);
        Assert.Equal(2, (await FindAsync(itemId)).Reserved);
    }

    [Fact]
    public async Task RenewingHolds_RefusesUnitsSoldSinceTheHoldEnded_AndHoldsNothing()
    {
        var itemId = await AddItemAsync();
        await StockedServiceAsync(itemId, 1);
        await InSessionAsync(service => service.ReserveAsync("order-a", [new StockRequest("mug", null, 1)], _now.AddMinutes(60), TestContext.Current.CancellationToken));
        await InSessionAsync(service => service.ReleaseAsync("order-a", "expired", TestContext.Current.CancellationToken));
        await InSessionAsync(service => service.ReserveAsync("order-b", [new StockRequest("mug", null, 1)], _now.AddMinutes(60), TestContext.Current.CancellationToken));

        var result = await InSessionAsync(service => service.RenewHoldsAsync("order-a", [new StockRequest("mug", null, 1)], _now.AddMinutes(60), TestContext.Current.CancellationToken));

        var shortage = Assert.Single(result.Shortages);
        Assert.Equal(0, shortage.Available);
        Assert.Equal(1, (await FindAsync(itemId)).Reserved);
    }

    /// <summary>
    /// SEC-C14 (round 5): a paid order is sold even without a hold, since refusing it would mean a refund, but it was
    /// silent: an order whose hold ran out and whose units another order took meanwhile drove the stock below zero and
    /// nobody was told. The sale now records a payment issue, once.
    /// </summary>
    [Fact]
    public async Task AnOrderPaidAfterItsUnitsWereSoldElsewhere_IsSoldAnyway_AndStaffAreToldOnce()
    {
        // Arrange: order-a's hold was let go, and order-b bought the last unit.
        var itemId = await AddItemAsync();
        await StockedServiceAsync(itemId, 1);
        await InSessionAsync(service => service.ReserveAsync("order-a", [new StockRequest("mug", null, 1)], _now.AddMinutes(60), TestContext.Current.CancellationToken));
        await InSessionAsync(service => service.ReleaseAsync("order-a", "replaced", TestContext.Current.CancellationToken));
        await InSessionAsync(service => service.ReserveAsync("order-b", [new StockRequest("mug", null, 1)], _now.AddMinutes(60), TestContext.Current.CancellationToken));
        await InSessionAsync(service => service.CommitAsync("order-b", [new StockRequest("mug", null, 1)], TestContext.Current.CancellationToken));

        var issues = new Mock<global::CrestApps.OrchardCore.Transactions.Services.IPaymentIssueRecorder>();
        issues.Setup(recorder => recorder.RecordAsync(It.IsAny<global::CrestApps.OrchardCore.Transactions.Models.PaymentIssue>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

        // Act: order-a is paid, and its completion is retried.
        await InSessionAsync(service => PayOrderAsync(service, issues.Object, "order-a"));
        await InSessionAsync(service => PayOrderAsync(service, issues.Object, "order-a"));

        // Assert
        Assert.Equal(-1, (await FindAsync(itemId)).OnHand);
        issues.Verify(recorder => recorder.RecordAsync(
            It.Is<global::CrestApps.OrchardCore.Transactions.Models.PaymentIssue>(issue =>
                issue.Kind == global::CrestApps.OrchardCore.Transactions.Models.PaymentIssueKinds.SoldWithoutStock &&
                issue.ReferenceType == global::CrestApps.OrchardCore.Checkout.CheckoutReferenceTypes.Order &&
                issue.ReferenceId == "order-a" &&
                issue.Message.Contains("Mug (1 sold, 0 were left)")),
            It.IsAny<CancellationToken>()), Times.Once());
    }

    [Fact]
    public async Task AnOrderPaidWithItsHold_OrWithoutOneWhileUnitsAreLeft_TellsNoOne()
    {
        // Arrange: order-a holds its unit; order-b's hold was let go, but units are left.
        var itemId = await AddItemAsync();
        await StockedServiceAsync(itemId, 5);
        await InSessionAsync(service => service.ReserveAsync("order-a", [new StockRequest("mug", null, 1)], _now.AddMinutes(60), TestContext.Current.CancellationToken));
        await InSessionAsync(service => service.ReserveAsync("order-b", [new StockRequest("mug", null, 1)], _now.AddMinutes(60), TestContext.Current.CancellationToken));
        await InSessionAsync(service => service.ReleaseAsync("order-b", "replaced", TestContext.Current.CancellationToken));

        var issues = new Mock<global::CrestApps.OrchardCore.Transactions.Services.IPaymentIssueRecorder>();

        // Act
        await InSessionAsync(service => PayOrderAsync(service, issues.Object, "order-a"));
        await InSessionAsync(service => PayOrderAsync(service, issues.Object, "order-b"));

        // Assert
        Assert.Equal(3, (await FindAsync(itemId)).OnHand);
        issues.VerifyNoOtherCalls();
    }

    // Pays an order of one mug through the Inventory order handler, as the checkout's completion does.
    private static async Task<bool> PayOrderAsync(DefaultInventoryService service, global::CrestApps.OrchardCore.Transactions.Services.IPaymentIssueRecorder issues, string orderId)
    {
        var site = new global::OrchardCore.Settings.SiteSettings();
        global::OrchardCore.Entities.EntityExtensions.Put(site, new InventorySettings());

        var siteService = new Mock<global::OrchardCore.Settings.ISiteService>();
        siteService.Setup(value => value.GetSiteSettingsAsync()).ReturnsAsync(site);

        var services = new ServiceCollection()
            .AddSingleton<IInventoryService>(service)
            .AddSingleton(siteService.Object)
            .AddSingleton(Clock())
            .AddSingleton(issues)
            .AddSingleton(typeof(Microsoft.Extensions.Localization.IStringLocalizer<>), typeof(CrestApps.OrchardCore.Tests.Telephony.Doubles.PassThroughStringLocalizer<>))
            .BuildServiceProvider();

        var handler = ActivatorUtilities.CreateInstance<global::CrestApps.OrchardCore.Inventory.Handlers.InventoryOrderEventHandler>(services);
        var order = new global::CrestApps.OrchardCore.Orders.Core.Models.Order
        {
            ItemId = orderId,
            OrderNumber = "1001",
            Total = 20m,
            Currency = "USD",
            Lines = [new global::CrestApps.OrchardCore.Orders.Core.Models.OrderLine { LineId = "l1", ContentItemId = "mug", Quantity = 1 }],
        };

        await handler.PaidAsync(new global::CrestApps.OrchardCore.Orders.Core.Services.OrderPaidContext(order), TestContext.Current.CancellationToken);

        return true;
    }

    [Fact]
    public async Task PaymentGate_AnOrderWhoseHoldEndedAndWhoseStockWasSold_IsRefusedBeforePayment()
    {
        // Arrange: order-a's hold ran out and was let go; then someone else bought the last unit.
        var itemId = await AddItemAsync();
        await StockedServiceAsync(itemId, 1);
        await InSessionAsync(service => service.ReserveAsync("order-a", [new StockRequest("mug", null, 1)], _now.AddMinutes(-1), TestContext.Current.CancellationToken));
        await InSessionAsync(service => service.ReleaseExpiredAsync(100, TestContext.Current.CancellationToken));
        await InSessionAsync(service => service.ReserveAsync("order-b", [new StockRequest("mug", null, 1)], _now.AddMinutes(60), TestContext.Current.CancellationToken));
        await InSessionAsync(service => service.CommitAsync("order-b", [new StockRequest("mug", null, 1)], TestContext.Current.CancellationToken));

        // Act
        var context = await InSessionAsync((_, session) => BeginPaymentAsync(session, "order-a", 1));

        // Assert
        Assert.True(context.IsRefused);
    }

    [Fact]
    public async Task PaymentGate_AnOrderWhoseHoldEndedWithStockLeft_IsHeldAgainBeforePayment()
    {
        // Arrange
        var itemId = await AddItemAsync();
        await StockedServiceAsync(itemId, 5);
        await InSessionAsync(service => service.ReserveAsync("order-a", [new StockRequest("mug", null, 2)], _now.AddMinutes(-1), TestContext.Current.CancellationToken));
        await InSessionAsync(service => service.ReleaseExpiredAsync(100, TestContext.Current.CancellationToken));

        // Act
        var context = await InSessionAsync((_, session) => BeginPaymentAsync(session, "order-a", 2));

        // Assert
        Assert.False(context.IsRefused);
        Assert.Equal(2, (await FindAsync(itemId)).Reserved);
    }

    /// <summary>
    /// SEC-C14: the gate placed holds only for lines that had none, so a hold with seconds left, or one past its end but
    /// not swept yet, passed the gate and was let go during 3-D Secure; the unit could then be sold to someone else and
    /// the paid order sold again without a hold. The gate now extends the order's holds for the payment.
    /// </summary>
    [Fact]
    public async Task PaymentGate_AHoldAboutToEnd_IsExtendedForThePayment()
    {
        // Arrange: order-a's hold ended a minute ago, and the sweep has not run yet.
        var itemId = await AddItemAsync();
        await StockedServiceAsync(itemId, 5);
        await InSessionAsync(service => service.ReserveAsync("order-a", [new StockRequest("mug", null, 2)], _now.AddMinutes(-1), TestContext.Current.CancellationToken));

        // Act
        var context = await InSessionAsync((_, session) => BeginPaymentAsync(session, "order-a", 2));
        var released = await InSessionAsync(service => service.ReleaseExpiredAsync(100, TestContext.Current.CancellationToken));

        // Assert: the sweep that runs during the payment leaves the hold alone.
        Assert.False(context.IsRefused);
        Assert.Equal(0, released);
        Assert.Equal(2, (await FindAsync(itemId)).Reserved);
    }

    /// <summary>
    /// Issue 1798, item 10: a hold is extended when its payment begins, and the sweep that lets expired holds go may have
    /// read it just before. Neither looked whether the other had changed it. The sweep committed first: the payment wrote its
    /// own copy over the released hold, which then held units that were free for anyone to buy. The payment is refused
    /// instead, before a provider is asked, and trying again holds the units again.
    /// </summary>
    [Fact]
    public async Task APaymentThatExtendsAHoldTheSweepJustReleased_IsRefused_AndTheNextTryHoldsTheUnitsAgain()
    {
        // Arrange: two units held for order-a, for one more minute.
        var cancellationToken = TestContext.Current.CancellationToken;
        var itemId = await AddItemAsync();
        await StockedServiceAsync(itemId, 5);
        await InSessionAsync(service => service.ReserveAsync("order-a", [new StockRequest("mug", null, 2)], _now.AddMinutes(1), cancellationToken));

        await using var paying = _store.CreateSession();

        // Act: the sweep, a minute later by its own clock, commits while the payment's hold is read and not yet saved.
        var context = await BeginPaymentAsync(paying, "order-a", 2, session => new DefaultInventoryService(
            session,
            new InterceptingItemStore(new StockItemStore(session), async () =>
            {
                await using var sweeping = _store.CreateSession();
                Assert.Equal(1, await CreateService(sweeping, Clock(_now.AddMinutes(2))).ReleaseExpiredAsync(100, cancellationToken));
                await sweeping.SaveChangesAsync(cancellationToken);
            }),
            new StockMovementStore(session),
            Clock()));

        // Assert: nothing is held by a hold that counts no units.
        Assert.True(context.IsRefused);
        Assert.Equal(0, (await FindAsync(itemId)).Reserved);
        Assert.DoesNotContain(await ListHoldsAsync("order-a"), hold => hold.Status == StockReservationStatus.Held);

        // The request that was refused goes on: what it saves afterwards, such as an agent checkout's message, is kept.
        await CreateService(paying, Clock()).ReserveAsync("order-b", [new StockRequest("mug", null, 1)], _now.AddMinutes(60), cancellationToken);
        await paying.SaveChangesAsync(cancellationToken);
        Assert.Single(await ListHoldsAsync("order-b"), hold => hold.Status == StockReservationStatus.Held);
        await InSessionAsync(service => service.ReleaseAsync("order-b", "The test is over.", cancellationToken));

        var again = await InSessionAsync((_, session) => BeginPaymentAsync(session, "order-a", 2));

        Assert.False(again.IsRefused);
        Assert.Equal(2, (await FindAsync(itemId)).Reserved);
        Assert.Single(await ListHoldsAsync("order-a"), hold => hold.Status == StockReservationStatus.Held);
    }

    /// <summary>
    /// Issue 1798, item 10, the other order: the payment extended the hold and committed, and the sweep released its own old
    /// copy over it, so the units were sold to someone else while the buyer was paying. The sweep's work is dropped instead,
    /// and its next run finds a hold that is still on time.
    /// </summary>
    [Fact]
    public async Task ASweepThatReadAHoldBeforeAPaymentExtendedIt_ReleasesNothing()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var itemId = await AddItemAsync();
        await StockedServiceAsync(itemId, 5);
        await InSessionAsync(service => service.ReserveAsync("order-a", [new StockRequest("mug", null, 2)], _now.AddMinutes(1), cancellationToken));

        await using var sweeping = _store.CreateSession();
        await CreateService(sweeping, Clock(_now.AddMinutes(2))).ReleaseExpiredAsync(100, cancellationToken);

        // Act: the payment begins, and its hold is committed, before the sweep commits.
        var context = await InSessionAsync((_, session) => BeginPaymentAsync(session, "order-a", 2));
        await Assert.ThrowsAsync<ConcurrencyException>(() => sweeping.SaveChangesAsync(cancellationToken));

        // Assert
        Assert.False(context.IsRefused);
        Assert.Equal(2, (await FindAsync(itemId)).Reserved);
        Assert.Equal(StockReservationStatus.Held, Assert.Single(await ListHoldsAsync("order-a")).Status);
    }

    private async Task<StockReservation[]> ListHoldsAsync(string orderId)
    {
        await using var session = _store.CreateSession();

        return (await session.Query<StockReservation, StockReservationIndex>(index => index.OrderId == orderId, InventoryConstants.CollectionName).ListAsync(TestContext.Current.CancellationToken)).ToArray();
    }

    // Asks the Inventory payment gate whether order-a's checkout may be paid, as the checkout does before payment. The gate
    // gets the request's session, and a session of its own for the holds.
    private async Task<global::CrestApps.OrchardCore.Checkout.Services.CheckoutPaymentBeginningContext> BeginPaymentAsync(ISession request, string orderId, int quantity, Func<ISession, IInventoryService> createService = null)
    {
        var order = new global::CrestApps.OrchardCore.Orders.Core.Models.Order
        {
            ItemId = orderId,
            OrderNumber = "1001",
            Lines = [new global::CrestApps.OrchardCore.Orders.Core.Models.OrderLine { LineId = "l1", ContentItemId = "mug", Quantity = quantity }],
        };

        var orders = new Mock<global::CrestApps.OrchardCore.Orders.Core.Services.IOrderStore>();
        orders.Setup(store => store.FindByIdAsync(orderId, It.IsAny<CancellationToken>())).ReturnsAsync(order);

        var site = new global::OrchardCore.Settings.SiteSettings();
        global::OrchardCore.Entities.EntityExtensions.Put(site, new InventorySettings());

        var siteService = new Mock<global::OrchardCore.Settings.ISiteService>();
        siteService.Setup(value => value.GetSiteSettingsAsync()).ReturnsAsync(site);

        var services = new ServiceCollection()
            .AddScoped(_ => _store.CreateSession())
            .AddScoped(provider => createService?.Invoke(provider.GetRequiredService<ISession>()) ?? CreateService(provider.GetRequiredService<ISession>(), Clock()))
            .AddSingleton(orders.Object)
            .AddSingleton(siteService.Object)
            .AddSingleton(Clock())
            .AddSingleton(typeof(Microsoft.Extensions.Localization.IStringLocalizer<>), typeof(CrestApps.OrchardCore.Tests.Telephony.Doubles.PassThroughStringLocalizer<>));

        var checkout = new global::CrestApps.OrchardCore.Checkout.CheckoutSession
        {
            SessionId = "session-a",
            ReferenceType = global::CrestApps.OrchardCore.Checkout.CheckoutReferenceTypes.Order,
            ReferenceId = orderId,
        };
        var context = new global::CrestApps.OrchardCore.Checkout.Services.CheckoutPaymentBeginningContext(new global::CrestApps.OrchardCore.Checkout.CheckoutFlow(checkout), "card");

        await TestShellScope.RunAsync(services, provider => ActivatorUtilities
            .CreateInstance<global::CrestApps.OrchardCore.Inventory.Handlers.InventoryHoldPaymentGate>(provider, request)
            .BeginningAsync(context, TestContext.Current.CancellationToken));

        return context;
    }

    [Fact]
    public async Task CancelingLetsTheHoldGo_AndExpiredHoldsAreLetGoBySweeping()
    {
        var itemId = await AddItemAsync();
        await StockedServiceAsync(itemId, 10);

        await InSessionAsync(service => service.ReserveAsync("canceled", [new StockRequest("mug", null, 2)], _now.AddMinutes(60), TestContext.Current.CancellationToken));
        await InSessionAsync(service => service.ReserveAsync("expired", [new StockRequest("mug", null, 3)], _now.AddMinutes(-1), TestContext.Current.CancellationToken));
        await InSessionAsync(service => service.ReserveAsync("open", [new StockRequest("mug", null, 4)], _now.AddMinutes(60), TestContext.Current.CancellationToken));
        Assert.Equal(9, (await FindAsync(itemId)).Reserved);

        await InSessionAsync(service => service.ReleaseAsync("canceled", "canceled", TestContext.Current.CancellationToken));
        await InSessionAsync(service => service.ReleaseAsync("canceled", "canceled", TestContext.Current.CancellationToken));
        Assert.Equal(7, (await FindAsync(itemId)).Reserved);

        Assert.Equal(1, await InSessionAsync(service => service.ReleaseExpiredAsync(100, TestContext.Current.CancellationToken)));
        Assert.Equal(4, (await FindAsync(itemId)).Reserved);

        // Nothing was sold, so nothing on hand changed.
        Assert.Equal(10, (await FindAsync(itemId)).OnHand);
    }

    [Fact]
    public async Task RebuildingRecountsTheHeldUnitsToo()
    {
        var itemId = await AddItemAsync();
        await StockedServiceAsync(itemId, 10);
        await InSessionAsync(service => service.ReserveAsync("order-a", [new StockRequest("mug", null, 3)], _now.AddMinutes(60), TestContext.Current.CancellationToken));

        await using (var session = _store.CreateSession())
        {
            var store = new StockItemStore(session);
            var item = await store.FindByIdAsync(itemId, TestContext.Current.CancellationToken);
            item.Reserved = 0;
            await store.UpdateAsync(item, TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var rebuilt = await InSessionAsync(service => service.RebuildAsync(itemId, TestContext.Current.CancellationToken));

        Assert.Equal(3, rebuilt.Item.Reserved);
    }

    [Fact]
    public async Task Availability_ListsAProductsVariants_AndCountsACartsOwnHoldsAsItsOwn()
    {
        var red = await AddItemAsync("shirt", "red", threshold: 2, title: "Shirt (Red)", sku: "RED");
        var blue = await AddItemAsync("shirt", "blue", threshold: 2, title: "Shirt (Blue)", sku: "BLUE");
        await StockedServiceAsync(red, 3);
        await StockedServiceAsync(blue, 1);

        // The buyer started checkout: their unpaid order holds 2 red shirts.
        await InSessionAsync(service => service.ReserveAsync("order-a", [new StockRequest("shirt", "red", 2)], _now.AddMinutes(60), TestContext.Current.CancellationToken));

        var orders = new Mock<CrestApps.OrchardCore.Orders.Core.Services.IOrderStore>();
        orders
            .Setup(store => store.ListUnpaidByCartAsync("cart-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync([new CrestApps.OrchardCore.Orders.Core.Models.Order { ItemId = "order-a" }]);

        var services = new ServiceCollection()
            .AddSingleton(orders.Object)
            .BuildServiceProvider();

        await using var session = _store.CreateSession();
        var provider = new CrestApps.OrchardCore.Inventory.Services.InventoryAvailabilityProvider(session, services, Clock());

        var everyone = await provider.GetAvailabilityAsync(new CrestApps.OrchardCore.Products.Core.Services.ProductAvailabilityRequest
        {
            Products = [new CrestApps.OrchardCore.Products.Core.Services.ProductStockKey("shirt", null)],
        }, TestContext.Current.CancellationToken);

        Assert.Equal(2, everyone.Count);
        Assert.Equal(1, everyone[new("shirt", "red")].Available);
        Assert.Equal(CrestApps.OrchardCore.Products.Core.Services.ProductAvailabilityStatus.LowStock, everyone[new("shirt", "blue")].Status);

        var theBuyer = await provider.GetAvailabilityAsync(new CrestApps.OrchardCore.Products.Core.Services.ProductAvailabilityRequest
        {
            Products = [new CrestApps.OrchardCore.Products.Core.Services.ProductStockKey("shirt", "red")],
            CartId = "cart-1",
        }, TestContext.Current.CancellationToken);

        Assert.Equal(3, Assert.Single(theBuyer).Value.Available);
    }

    private Task<StockChangeResult> StockedServiceAsync(string itemId, int onHand)
        => InSessionAsync(service => service.SetCountAsync(itemId, onHand, null, _admin, TestContext.Current.CancellationToken));

    private async Task<StockItem> FindAsync(string itemId)
    {
        await using var session = _store.CreateSession();

        return await new StockItemStore(session).FindByIdAsync(itemId, TestContext.Current.CancellationToken);
    }

    private async Task<IReadOnlyList<StockMovement>> MovementsAsync(string itemId)
    {
        await using var session = _store.CreateSession();

        return (await new StockMovementStore(session).PageAsync(itemId, 0, 100, TestContext.Current.CancellationToken)).Movements;
    }

    private async Task SyncAsync(ContentItem product, InventorySettings settings)
    {
        await using var session = _store.CreateSession();
        await new InventoryProductSynchronizer(new StockItemStore(session), Clock()).SyncAsync(product.ContentItemId, product, typeHasInventory: true, settings, TestContext.Current.CancellationToken);
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task<IReadOnlyList<StockItem>> ListAsync(string contentItemId)
    {
        await using var session = _store.CreateSession();

        return await new StockItemStore(session).ListByProductAsync(contentItemId, TestContext.Current.CancellationToken);
    }

    private static ContentItem CreateShirt(params (string Id, string Color, string Sku)[] variants)
    {
        var shirt = new ContentItem { ContentType = "Shirt", ContentItemId = "shirt", DisplayText = "Shirt" };

        shirt.Apply(nameof(ProductPart), new ProductPart { Sku = "SHIRT" });
        shirt.Apply(nameof(ProductVariantsPart), new ProductVariantsPart
        {
            Options = [new ProductOption { Name = "Color", Values = [.. variants.Select(variant => variant.Color)] }],
            Variants = [.. variants.Select(variant => new ProductVariant
            {
                VariantId = variant.Id,
                Sku = variant.Sku,
                Options = new(StringComparer.OrdinalIgnoreCase) { ["Color"] = variant.Color },
            })],
        });

        return shirt;
    }

    // Runs an action the first time a product's stock item is looked up, then answers as the store does.
    private sealed class InterceptingItemStore : IStockItemStore
    {
        private readonly StockItemStore _inner;
        private Func<Task> _before;

        public InterceptingItemStore(StockItemStore inner, Func<Task> before)
        {
            _inner = inner;
            _before = before;
        }

        public async Task<StockItem> FindAsync(string contentItemId, string variantId, string locationId = InventoryConstants.DefaultLocationId, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Exchange(ref _before, null) is { } before)
            {
                await before();
            }

            return await _inner.FindAsync(contentItemId, variantId, locationId, cancellationToken);
        }

        public ValueTask<StockItem> FindByIdAsync(string stockItemId, CancellationToken cancellationToken = default)
            => _inner.FindByIdAsync(stockItemId, cancellationToken);

        public Task<IReadOnlyList<StockItem>> ListByProductAsync(string contentItemId, CancellationToken cancellationToken = default)
            => _inner.ListByProductAsync(contentItemId, cancellationToken);

        public Task<StockItem> FindBySkuAsync(string sku, string locationId = InventoryConstants.DefaultLocationId, CancellationToken cancellationToken = default)
            => _inner.FindBySkuAsync(sku, locationId, cancellationToken);

        public Task<IReadOnlyList<StockItem>> ListForExportAsync(int skip, int take, CancellationToken cancellationToken = default)
            => _inner.ListForExportAsync(skip, take, cancellationToken);

        public Task<(int Count, IReadOnlyList<StockItem> Items)> PageAsync(StockItemQuery query, int skip, int take, CancellationToken cancellationToken = default)
            => _inner.PageAsync(query, skip, take, cancellationToken);

        public ValueTask CreateAsync(StockItem item, CancellationToken cancellationToken = default)
            => _inner.CreateAsync(item, cancellationToken);

        public ValueTask UpdateAsync(StockItem item, CancellationToken cancellationToken = default)
            => _inner.UpdateAsync(item, cancellationToken);
    }
}
