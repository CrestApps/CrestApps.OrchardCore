using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Assets.Agreements;
using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Assets.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Assets;

/// <summary>
/// The discovery seam and agreement quantities (WP11-T03): a discovered device is one asset by source and key, a second
/// upsert of the same device changes nothing, a value a person kept by hand is never overwritten, and an agreement's
/// Assets of the account quantity counts the account's active assets of the types that count on agreements.
/// </summary>
public sealed class AssetDiscoveryTests
{
    private const string Source = "Rmm";

    [Fact]
    public async Task UpsertTwice_NoChange()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var type = await AssetCmdbHarness.AddTypeAsync(harness, "Workstation");
        var device = Device(type.ItemId);

        // Act
        var first = await harness.RunAsync(services => Discovery(services).UpsertAsync(Source, device, TestContext.Current.CancellationToken));
        var stamp = await harness.RunAsync(async services => (await services.GetRequiredService<AssetStore>().FindByIdAsync(first.AssetId)).ModifiedUtc, commit: false);
        var second = await harness.RunAsync(services => Discovery(services).UpsertAsync(Source, Device(type.ItemId), TestContext.Current.CancellationToken));
        var assets = await harness.RunAsync(services => services.GetRequiredService<AssetStore>().SearchAsync(null, 10, TestContext.Current.CancellationToken), commit: false);

        // Assert
        Assert.Equal(AssetDiscoveryOutcome.Created, first.Outcome);
        Assert.Equal(AssetDiscoveryOutcome.Unchanged, second.Outcome);
        Assert.Equal(first.AssetId, second.AssetId);
        var asset = Assert.Single(assets);
        Assert.Null(stamp);
        Assert.Null(asset.ModifiedUtc);
        Assert.Equal("DESKTOP-01", asset.Name);
        Assert.Equal("16 GB", asset.Attributes["Memory"]);
        Assert.Equal(Source, Assert.Single(asset.ExternalKeys).Source);
    }

    [Fact]
    public async Task ManualField_Kept()
    {
        // Arrange: a discovered asset a person renamed, whose memory the source now reports changed too.
        await using var harness = await CreateAsync();
        var type = await AssetCmdbHarness.AddTypeAsync(harness, "Workstation");
        var created = await harness.RunAsync(services => Discovery(services).UpsertAsync(Source, Device(type.ItemId), TestContext.Current.CancellationToken));
        await harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<AssetManager>();
            var asset = await manager.FindByIdAsync(created.AssetId);
            var before = AssetFields.Snapshot(asset);

            asset.Name = "Reception desktop";
            AssetFields.MarkChanged(before, asset);
            await manager.UpdateAsync(asset);
        });
        var reported = Device(type.ItemId);

        reported.Attributes["Memory"] = "32 GB";

        // Act
        var result = await harness.RunAsync(services => Discovery(services).UpsertAsync(Source, reported, TestContext.Current.CancellationToken));
        var stored = await harness.RunAsync(services => services.GetRequiredService<AssetStore>().FindByIdAsync(created.AssetId).AsTask(), commit: false);

        // Assert
        Assert.Equal(AssetDiscoveryOutcome.Updated, result.Outcome);
        Assert.Equal("Reception desktop", stored.Name);
        Assert.Equal("32 GB", stored.Attributes["Memory"]);
        Assert.Equal([AssetFields.Name], stored.ManualFields);
    }

    [Fact]
    public async Task ADeliveredDevice_ThatLaterGetsAnAgent_IsMatchedBySerialNumber_NotMadeASecondAsset()
    {
        // Arrange: an asset delivered to the customer (no discovery key), then its RMM agent reports it.
        await using var harness = await CreateAsync();
        var type = await AddCountedTypeAsync(harness, "Workstation", counts: true);
        var delivered = await AddOwnedAsync(harness, type, "Delivered laptop", "acct-1", asset => asset.SerialNumber = "SN-123");

        // Act
        var result = await harness.RunAsync(services => Discovery(services).UpsertAsync(Source, Device(type.ItemId), TestContext.Current.CancellationToken));
        var again = await harness.RunAsync(services => Discovery(services).UpsertAsync(Source, Device(type.ItemId), TestContext.Current.CancellationToken));
        var assets = await harness.RunAsync(services => services.GetRequiredService<AssetStore>().SearchAsync(null, 10, TestContext.Current.CancellationToken), commit: false);
        var quantity = await harness.RunAsync(services => new AccountAssetsQuantitySource(services.GetRequiredService<AssetStore>(), services.GetRequiredService<AssetTypeStore>())
            .GetQuantityAsync(new Agreement { AccountId = "acct-1" }, new DateOnly(2026, 11, 16), TestContext.Current.CancellationToken), commit: false);

        // Assert: one asset, which now carries the device's key, so it is counted once.
        Assert.Equal(AssetDiscoveryOutcome.Updated, result.Outcome);
        Assert.Equal(delivered.ItemId, result.AssetId);
        Assert.Equal(AssetDiscoveryOutcome.Unchanged, again.Outcome);
        var asset = Assert.Single(assets);
        Assert.Equal("dev-1", Assert.Single(asset.ExternalKeys).Key);
        Assert.Equal(1m, quantity);
    }

    [Fact]
    public async Task ASerialNumberTwoAssetsShare_MatchesNeither()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var type = await AddCountedTypeAsync(harness, "Workstation", counts: true);
        await AddOwnedAsync(harness, type, "Laptop A", "acct-1", asset => asset.SerialNumber = "SN-123");
        await AddOwnedAsync(harness, type, "Laptop B", "acct-1", asset => asset.SerialNumber = "SN-123");

        // Act
        var result = await harness.RunAsync(services => Discovery(services).UpsertAsync(Source, Device(type.ItemId), TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(AssetDiscoveryOutcome.Created, result.Outcome);
    }

    [Fact]
    public async Task Quantity_ActiveOfTypes()
    {
        // Arrange: the account's workstations and servers count; its printer type doesn't; another account's don't.
        await using var harness = await CreateAsync();
        var workstation = await AddCountedTypeAsync(harness, "Workstation", counts: true);
        var server = await AddCountedTypeAsync(harness, "Server", counts: true);
        var printer = await AddCountedTypeAsync(harness, "Printer", counts: false);

        await AddOwnedAsync(harness, workstation, "WS 1", "acct-1");
        await AddOwnedAsync(harness, workstation, "WS 2", "acct-1", asset => asset.LifecycleState = AssetLifecycleState.Deployed);
        await AddOwnedAsync(harness, server, "SRV 1", "acct-1");
        await AddOwnedAsync(harness, workstation, "WS in stock", "acct-1", asset => asset.LifecycleState = AssetLifecycleState.InStock);
        await AddOwnedAsync(harness, workstation, "WS retired", "acct-1", asset => asset.Status = AssetStatus.Retired);
        await AddOwnedAsync(harness, printer, "Printer", "acct-1");
        await AddOwnedAsync(harness, workstation, "Other WS", "acct-2");

        // Act
        var quantity = await harness.RunAsync(services => new AccountAssetsQuantitySource(services.GetRequiredService<AssetStore>(), services.GetRequiredService<AssetTypeStore>())
            .GetQuantityAsync(new Agreement { AccountId = "acct-1" }, new DateOnly(2026, 11, 16), TestContext.Current.CancellationToken), commit: false);
        var none = await harness.RunAsync(services => new AccountAssetsQuantitySource(services.GetRequiredService<AssetStore>(), services.GetRequiredService<AssetTypeStore>())
            .GetQuantityAsync(new Agreement(), new DateOnly(2026, 11, 16), TestContext.Current.CancellationToken), commit: false);

        // Assert
        Assert.Equal(3m, quantity);
        Assert.Null(none);
    }

    private static DiscoveredAsset Device(string typeId)
        => new()
        {
            Key = "dev-1",
            AssetTypeId = typeId,
            Name = "DESKTOP-01",
            SerialNumber = "SN-123",
            Manufacturer = "Contoso",
            Attributes = new(StringComparer.OrdinalIgnoreCase) { ["Memory"] = "16 GB" },
        };

    private static IAssetDiscoveryService Discovery(IServiceProvider services)
        => services.GetRequiredService<IAssetDiscoveryService>();

    private static Task<CrestApps.OrchardCore.Tests.Calendars.CalendarTestHarness> CreateAsync()
        => AssetCmdbHarness.CreateAsync(services => services.AddScoped<IAssetDiscoveryService, AssetDiscoveryService>());

    private static Task<AssetType> AddCountedTypeAsync(CrestApps.OrchardCore.Tests.Calendars.CalendarTestHarness harness, string name, bool counts)
        => harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<AssetTypeManager>();
            var type = await manager.NewAsync();

            type.Name = name;
            type.CountsOnAgreements = counts;
            await manager.CreateAsync(type);

            return type;
        });

    private static Task<Asset> AddOwnedAsync(CrestApps.OrchardCore.Tests.Calendars.CalendarTestHarness harness, AssetType type, string name, string accountId, Action<Asset> configure = null)
        => AssetCmdbHarness.AddAssetAsync(harness, type, name, asset =>
        {
            asset.OwnerKind = AssetOwnerKind.Account;
            asset.OwnerId = accountId;
            configure?.Invoke(asset);
        });
}
