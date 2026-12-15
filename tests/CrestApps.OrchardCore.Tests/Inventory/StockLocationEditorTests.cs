using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Migrations;
using CrestApps.OrchardCore.Inventory.Services;
using CrestApps.OrchardCore.Inventory.ViewModels;
using CrestApps.OrchardCore.Tests.Utilities;
using Moq;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Modules;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Inventory;

/// <summary>
/// Pins the location list of Settings › Commerce › Inventory, moved into <see cref="StockLocationEditor"/>: which rows are
/// kept and which need a name, and how saving adds, renames, reorders and removes the site's own locations in the store, on
/// a real SQLite store.
/// </summary>
public sealed class StockLocationEditorTests : IAsyncLifetime
{
    private static readonly DateTime _now = new(2026, 11, 2, 12, 0, 0, DateTimeKind.Utc);

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"crestapps-stock-location-editor-{Guid.NewGuid():N}.db");
    private IStore _store;

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_path};Pooling=False"));
        _store.RegisterIndexes([new StockItemIndexProvider(), new StockMovementIndexProvider(), new StockReservationIndexProvider(), new StockLocationIndexProvider()], InventoryConstants.CollectionName);
        await _store.InitializeAsync(TestContext.Current.CancellationToken);
        await _store.InitializeCollectionAsync(InventoryConstants.CollectionName, TestContext.Current.CancellationToken);

        await using var session = _store.CreateSession();
        var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await new InventoryMigrations(Mock.Of<IContentDefinitionManager>()) { SchemaBuilder = new SchemaBuilder(_store.Configuration, transaction) }.CreateAsync();
        await transaction.CommitAsync(TestContext.Current.CancellationToken);
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _path);

        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// The blank row to add a location with and a row marked for removal are dropped, but the default location is kept
    /// even when marked; the kept rows are trimmed and a new one gets an id.
    /// </summary>
    [Fact]
    public void Parse_DropsBlankAndRemovedRows_ButNeverTheDefault()
    {
        // Arrange
        List<InventoryLocationViewModel> rows =
        [
            new() { LocationId = InventoryConstants.DefaultLocationId, Name = " Warehouse ", Remove = true },
            new() { LocationId = "shop-1", Name = "Shop", Address = " 1 Main St ", Remove = true },
            new() { LocationId = " annex ", Name = "Annex", Address = " " },
            new() { Name = " New store " },
            null,
            new(),
        ];

        // Act
        var (locations, withoutName) = StockLocationEditor.Parse(rows);

        // Assert
        Assert.Empty(withoutName);
        Assert.Equal([InventoryConstants.DefaultLocationId, "annex"], locations.Take(2).Select(location => location.LocationId));
        Assert.Equal(["Warehouse", "Annex", "New store"], locations.Select(location => location.Name));
        Assert.Null(locations[1].Address);
        Assert.False(string.IsNullOrWhiteSpace(locations[2].LocationId));
    }

    /// <summary>
    /// A kept row without a name, the default location's included, is reported by its index; a row with only an address
    /// is kept and needs a name.
    /// </summary>
    [Fact]
    public void Parse_KeptRowsWithoutAName_AreReportedByIndex()
    {
        // Arrange
        List<InventoryLocationViewModel> rows =
        [
            new() { LocationId = InventoryConstants.DefaultLocationId, Name = " " },
            new() { Name = "Shop" },
            new() { Address = "2 High St" },
        ];

        // Act
        var (locations, withoutName) = StockLocationEditor.Parse(rows);

        // Assert
        Assert.Equal([0, 2], withoutName);
        Assert.Equal(3, locations.Count);
        Assert.Equal("2 High St", locations[2].Address);
    }

    /// <summary>
    /// A repeated id is kept once, and no more than <see cref="StockLocationEditor.MaxLocations"/> locations are kept.
    /// </summary>
    [Fact]
    public void Parse_RepeatedIdsAndTooManyRows_AreCut()
    {
        // Arrange
        var rows = Enumerable.Range(1, StockLocationEditor.MaxLocations + 5).Select(number => new InventoryLocationViewModel { LocationId = $"loc-{number}", Name = $"Location {number}" }).ToList();
        rows.Insert(1, new InventoryLocationViewModel { LocationId = "loc-1", Name = "Again" });

        // Act
        var (locations, _) = StockLocationEditor.Parse(rows);

        // Assert
        Assert.Equal(StockLocationEditor.MaxLocations, locations.Count);
        Assert.Equal("Location 1", locations[0].Name);
        Assert.Equal("loc-2", locations[1].LocationId);
    }

    /// <summary>
    /// The list edits the site's own locations only, in order; a location owned by another record is left out.
    /// </summary>
    [Fact]
    public void GetSiteLocations_LeavesOutOwnedLocations()
    {
        // Arrange
        InventoryLocation[] all =
        [
            new() { LocationId = InventoryConstants.DefaultLocationId, Name = "Warehouse" },
            new() { LocationId = "van-12", Name = "Van 12", OwnerKind = "Asset", OwnerId = "asset-12" },
            new() { LocationId = "shop-1", Name = "Shop" },
        ];

        // Act
        var listed = StockLocationEditor.GetSiteLocations(all);

        // Assert
        Assert.Equal([InventoryConstants.DefaultLocationId, "shop-1"], listed.Select(location => location.LocationId));
    }

    /// <summary>
    /// Saving renames and reorders the site's locations keeping their ids, adds the new ones, removes the ones left out
    /// except the default, and never touches a location owned by another record.
    /// </summary>
    [Fact]
    public async Task SaveAsync_AddsRenamesReordersAndRemoves_KeepingTheDefaultAndOwnedLocations()
    {
        // Arrange
        await InSessionAsync(async store =>
        {
            await store.CreateAsync(new StockLocation { ItemId = InventoryConstants.DefaultLocationId, Name = "Warehouse", Position = 1, CreatedUtc = _now.AddDays(-9) });
            await store.CreateAsync(new StockLocation { ItemId = "shop-1", Name = "Shop", Address = "1 Main St", Position = 2, CreatedUtc = _now.AddDays(-9) });
            await store.CreateAsync(new StockLocation { ItemId = "annex", Name = "Annex", Position = 3, CreatedUtc = _now.AddDays(-9) });
            await store.CreateAsync(new StockLocation { ItemId = "van-12", Name = "Van 12", OwnerKind = "Asset", OwnerId = "asset-12", Position = 1, CreatedUtc = _now.AddDays(-9) });
        });

        List<InventoryLocation> locations =
        [
            new() { LocationId = "shop-1", Name = "Downtown shop", Address = "1 Main Street" },
            new() { LocationId = "outlet", Name = "Outlet" },
        ];

        // Act
        await InSessionAsync(store => StockLocationEditor.SaveAsync(store, Clock(), locations));

        // Assert
        var stored = await InSessionAsync(async store => (await store.GetAllAsync()).ToDictionary(location => location.ItemId));

        Assert.Equal(["default", "outlet", "shop-1", "van-12"], stored.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("Downtown shop", stored["shop-1"].Name);
        Assert.Equal("1 Main Street", stored["shop-1"].Address);
        Assert.Equal(1, stored["shop-1"].Position);
        Assert.Equal(_now.AddDays(-9), stored["shop-1"].CreatedUtc);
        Assert.Equal("Outlet", stored["outlet"].Name);
        Assert.Equal(2, stored["outlet"].Position);
        Assert.Equal(_now, stored["outlet"].CreatedUtc);
        Assert.Equal("Warehouse", stored["default"].Name);
        Assert.Equal("Van 12", stored["van-12"].Name);
        Assert.Equal("asset-12", stored["van-12"].OwnerId);
    }

    private static IClock Clock()
    {
        var clock = new Mock<IClock>();
        clock.Setup(value => value.UtcNow).Returns(_now);

        return clock.Object;
    }

    private async Task InSessionAsync(Func<StockLocationStore, Task> work)
    {
        await using var session = _store.CreateSession();
        await work(new StockLocationStore(session));
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task<T> InSessionAsync<T>(Func<StockLocationStore, Task<T>> work)
    {
        await using var session = _store.CreateSession();
        var result = await work(new StockLocationStore(session));
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);

        return result;
    }
}
