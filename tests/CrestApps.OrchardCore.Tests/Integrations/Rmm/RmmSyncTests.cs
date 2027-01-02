using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Integrations.Rmm;
using CrestApps.OrchardCore.Integrations.Rmm.Core.Services;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using CrestApps.OrchardCore.Integrations.Rmm.Services;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Integrations.Rmm;

/// <summary>
/// WP15-T05: device sync keeps a device record each, maps it to its organization's account, feeds Assets, counts
/// devices for agreements, and asks the triage desk once to map each organization nobody mapped.
/// </summary>
public sealed class RmmSyncTests
{
    [Fact]
    public async Task Sync_MapsDevicesAndAsksOnceToMapTheRest()
    {
        await using var harness = await RmmTestHarness.CreateAsync();
        await harness.AddConnectionAsync(connection => connection.AssetTypeId = "type-computer");
        await harness.MapAsync("org-1", "acc-1");
        harness.Provider.Devices.AddRange(
        [
            new RmmDeviceInfo { ExternalId = "dev-1", ExternalOrganizationId = "org-1", Name = "PC-1", SerialNumber = "SN1" },
            new RmmDeviceInfo { ExternalId = "dev-2", ExternalOrganizationId = "org-1", Name = "PC-2" },
            new RmmDeviceInfo { ExternalId = "dev-3", ExternalOrganizationId = "org-2", Name = "SRV-1" },
            new RmmDeviceInfo { ExternalId = "dev-4", ExternalOrganizationId = "org-2", Name = "SRV-2" },
        ]);

        var first = await harness.SyncAsync();
        var second = await harness.SyncAsync();

        Assert.True(first.Succeeded, first.Error);
        Assert.Equal(4, first.Devices.Count);
        Assert.Equal(2, first.Unmapped);
        Assert.Equal(4, (await harness.DevicesAsync()).Count);

        // One triage ticket for org-2, however many syncs see it.
        var request = Assert.Single(harness.Created);
        Assert.Equal(RmmTestHarness.TriageDesk, request.DeskId);
        Assert.Contains("org-2", request.Subject, StringComparison.Ordinal);
        Assert.True(second.Succeeded);

        // The ticket commits mid-sync; the connection is still one record, with its last sync.
        var connection = Assert.Single(await harness.ConnectionsAsync());
        Assert.Equal(RmmTestHarness.Now, connection.LastSyncUtc);
    }

    [Fact]
    public async Task Sync_AfterMapping_ClearsTheMappingTicket()
    {
        await using var harness = await RmmTestHarness.CreateAsync();
        await harness.AddConnectionAsync(connection => connection.AutoResolve = true);
        harness.Provider.Devices.Add(new RmmDeviceInfo { ExternalId = "dev-3", ExternalOrganizationId = "org-2", Name = "SRV-1" });

        await harness.SyncAsync();
        await harness.MapAsync("org-2", "acc-2");
        var result = await harness.SyncAsync();

        Assert.Equal(0, result.Unmapped);
        Assert.Equal("acc-2", Assert.Single(await harness.DevicesAsync()).AccountId);
        Assert.Equal(RmmAlertStatus.Cleared, Assert.Single(await harness.AlertsAsync()).Status);
        Assert.Single(harness.Updates);
    }

    [Fact]
    public async Task Sync_KeepsADeviceTheToolDropped_ButStopsCountingIt()
    {
        await using var harness = await RmmTestHarness.CreateAsync();
        await harness.AddConnectionAsync();
        await harness.MapAsync("org-1", "acc-1");
        harness.Provider.Devices.AddRange(
        [
            new RmmDeviceInfo { ExternalId = "dev-1", ExternalOrganizationId = "org-1", Name = "PC-1" },
            new RmmDeviceInfo { ExternalId = "dev-2", ExternalOrganizationId = "org-1", Name = "PC-2" },
        ]);

        await harness.SyncAsync();
        harness.Provider.Devices.RemoveAt(1);
        await harness.SyncAsync();

        var devices = await harness.DevicesAsync();
        Assert.Equal(2, devices.Count);
        Assert.False(devices.Single(device => device.ExternalId == "dev-2").Active);

        var quantity = await harness.InScopeAsync(services => new RmmDeviceQuantitySource(services.GetRequiredService<RmmDeviceStore>())
            .GetQuantityAsync(new Agreement { AccountId = "acc-1" }, new DateOnly(2026, 12, 14), TestContext.Current.CancellationToken));

        Assert.Equal(1m, quantity);
    }

    [Fact]
    public async Task TwoSyncsAtOnce_StoreEachDeviceOnce_AndCountItOnce()
    {
        // Arrange: a click on Sync while the scheduled sync runs; the tool is slow to list.
        await using var harness = await RmmTestHarness.CreateAsync();
        await harness.AddConnectionAsync();
        await harness.MapAsync("org-1", "acc-1");
        harness.Provider.Listing = new RaceWindow(2, TimeSpan.FromMilliseconds(200));
        harness.Provider.Devices.AddRange(
        [
            new RmmDeviceInfo { ExternalId = "dev-1", ExternalOrganizationId = "org-1", Name = "PC-1" },
            new RmmDeviceInfo { ExternalId = "dev-2", ExternalOrganizationId = "org-1", Name = "PC-2" },
        ]);

        // Act
        var results = await Task.WhenAll(Task.Run(harness.SyncAsync), Task.Run(harness.SyncAsync));

        // Assert
        Assert.All(results, result => Assert.True(result.Succeeded, result.Error));
        var devices = await harness.DevicesAsync();
        Assert.Equal(["dev-1", "dev-2"], devices.Select(device => device.ExternalId).Order(StringComparer.Ordinal));

        var quantity = await harness.InScopeAsync(services => new RmmDeviceQuantitySource(services.GetRequiredService<RmmDeviceStore>())
            .GetQuantityAsync(new Agreement { AccountId = "acc-1" }, new DateOnly(2026, 12, 14), TestContext.Current.CancellationToken));

        Assert.Equal(2m, quantity);
    }

    [Fact]
    public async Task ADeviceStoredTwiceBefore_IsCountedOnce_AfterTheNextSync()
    {
        // Arrange: two copies of dev-1, as syncs that ran at the same time stored them before the lock.
        await using var harness = await RmmTestHarness.CreateAsync();
        await harness.AddConnectionAsync();
        await harness.MapAsync("org-1", "acc-1");
        await harness.InScopeAsync(async services =>
        {
            var store = services.GetRequiredService<RmmDeviceStore>();

            foreach (var id in new[] { "copy-1", "copy-2" })
            {
                await store.CreateAsync(new RmmDevice { ItemId = id, ConnectionId = "conn-1", ExternalId = "dev-1", ExternalOrganizationId = "org-1", AccountId = "acc-1", Active = true }, TestContext.Current.CancellationToken);
            }

            return true;
        });
        harness.Provider.Devices.Add(new RmmDeviceInfo { ExternalId = "dev-1", ExternalOrganizationId = "org-1", Name = "PC-1" });

        // Act
        await harness.SyncAsync();

        // Assert
        var devices = await harness.DevicesAsync();
        Assert.Equal(2, devices.Count);
        Assert.Single(devices, device => device.Active);

        var quantity = await harness.InScopeAsync(services => new RmmDeviceQuantitySource(services.GetRequiredService<RmmDeviceStore>())
            .GetQuantityAsync(new Agreement { AccountId = "acc-1" }, new DateOnly(2026, 12, 14), TestContext.Current.CancellationToken));

        Assert.Equal(1m, quantity);
    }

    [Fact]
    public async Task QuantitySource_HasNoQuantityWithoutAnAccount()
    {
        await using var harness = await RmmTestHarness.CreateAsync();

        var quantity = await harness.InScopeAsync(services => new RmmDeviceQuantitySource(services.GetRequiredService<RmmDeviceStore>())
            .GetQuantityAsync(new Agreement(), new DateOnly(2026, 12, 14), TestContext.Current.CancellationToken));

        Assert.Null(quantity);
    }

    [Fact]
    public async Task AssetDiscovery_HandsDevicesToAssets_OwnedByTheirAccount()
    {
        await using var harness = await RmmTestHarness.CreateAsync();
        await harness.AddConnectionAsync(connection => connection.AssetTypeId = "type-computer");
        await harness.MapAsync("org-1", "acc-1");
        harness.Provider.Devices.AddRange(
        [
            new RmmDeviceInfo { ExternalId = "dev-1", ExternalOrganizationId = "org-1", Name = "PC-1", SerialNumber = "SN1", Manufacturer = "Contoso", Model = "M1", OperatingSystem = "Windows 11" },
            new RmmDeviceInfo { ExternalId = "dev-9", ExternalOrganizationId = "org-9", Name = "Unknown" },
        ]);

        var assets = await harness.InScopeAsync(services => new RmmAssetDiscoverySource(services.GetRequiredService<RmmConnectionStore>(), services.GetRequiredService<IRmmSyncService>())
            .DiscoverAsync(TestContext.Current.CancellationToken));

        Assert.Equal(2, assets.Count);

        var mapped = assets.Single(asset => asset.Name == "PC-1");
        Assert.Equal("conn-1:dev-1", mapped.Key);
        Assert.Equal("type-computer", mapped.AssetTypeId);
        Assert.Equal(AssetOwnerKind.Account, mapped.OwnerKind);
        Assert.Equal("acc-1", mapped.OwnerId);
        Assert.Equal("SN1", mapped.SerialNumber);
        Assert.Equal("Windows 11", mapped.Attributes["OperatingSystem"]);

        var unmapped = assets.Single(asset => asset.Name == "Unknown");
        Assert.Null(unmapped.OwnerKind);
        Assert.Null(unmapped.OwnerId);
    }

    [Fact]
    public async Task Sync_WhenTheToolFails_NeverShowsTheToolsOwnWords()
    {
        // Arrange
        await using var harness = await RmmTestHarness.CreateAsync();
        await harness.AddConnectionAsync();
        harness.Provider.ListFailure = new HttpRequestException("Connection refused (10.0.0.5:8443)");

        // Act
        var result = await harness.SyncAsync();

        // Assert: the message can't be used to learn which hosts answer on the site's network; the log has it.
        Assert.False(result.Succeeded);
        Assert.StartsWith("The RMM tool could not be reached", result.Error, StringComparison.Ordinal);
        Assert.DoesNotContain("10.0.0.5", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sync_OfAConnectionWithAMissingProvider_SaysSo()
    {
        await using var harness = await RmmTestHarness.CreateAsync();
        await harness.AddConnectionAsync(connection => connection.Provider = "Gone");

        var result = await harness.SyncAsync();

        Assert.False(result.Succeeded);
        Assert.Contains("Gone", result.Error, StringComparison.Ordinal);
    }
}
