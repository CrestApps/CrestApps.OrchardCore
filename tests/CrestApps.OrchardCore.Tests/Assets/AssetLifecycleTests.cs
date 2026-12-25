using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Assets.Services;
using Microsoft.Extensions.DependencyInjection;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Tests.Assets;

/// <summary>
/// Life cycle, keys and licenses (WP11-T02): a warranty and a software license are noticed once for each end date,
/// within the lead days; an external key names one asset; a person's edit of a discovered asset keeps the fields they
/// changed; a license can't be installed on more assets than its seats.
/// </summary>
public sealed class AssetLifecycleTests
{
    private static readonly DateOnly _today = new(2026, 11, 16);

    [Fact]
    public async Task ExpiryNotice_Once()
    {
        // Arrange: a warranty ending in 10 days, one ending in 90 days and a license expiring in 20 days.
        var notifier = new RecordingExpiryNotifier();
        await using var harness = await AssetCmdbHarness.CreateAsync(services => services.AddSingleton<IAssetExpiryNotifier>(notifier));
        var type = await AssetCmdbHarness.AddTypeAsync(harness);
        var soon = await AssetCmdbHarness.AddAssetAsync(harness, type, "Firewall", asset => asset.Warranty = new AssetWarranty { EndDate = _today.AddDays(10) });
        await AssetCmdbHarness.AddAssetAsync(harness, type, "Switch", asset => asset.Warranty = new AssetWarranty { EndDate = _today.AddDays(90) });
        var license = await harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<SoftwareLicenseManager>();
            var item = await manager.NewAsync();

            item.Product = "Office suite";
            item.Seats = 5;
            item.ExpiresOn = _today.AddDays(20);
            item.AssetIds = [soon.ItemId];
            await manager.CreateAsync(item);

            return item;
        });

        // Act: two runs the same day, then the license is renewed to a date inside the lead days again.
        var first = await harness.RunAsync(services => services.GetRequiredService<AssetExpiryNotices>().SendDueAsync(_today, TestContext.Current.CancellationToken));
        var second = await harness.RunAsync(services => services.GetRequiredService<AssetExpiryNotices>().SendDueAsync(_today.AddDays(1), TestContext.Current.CancellationToken));
        await harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<SoftwareLicenseManager>();
            var stored = await manager.FindByIdAsync(license.ItemId);

            stored.ExpiresOn = _today.AddDays(25);
            await manager.UpdateAsync(stored);
        });
        var afterRenewal = await harness.RunAsync(services => services.GetRequiredService<AssetExpiryNotices>().SendDueAsync(_today.AddDays(2), TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(2, first);
        Assert.Equal(0, second);
        Assert.Equal(1, afterRenewal);
        Assert.Equal(["Firewall"], notifier.Warranties);
        Assert.Equal(["Office suite " + _today.AddDays(20).ToString("O"), "Office suite " + _today.AddDays(25).ToString("O")], notifier.Licenses);
    }

    [Fact]
    public async Task ExternalKey_NamesOneAsset()
    {
        // Arrange
        await using var harness = await AssetCmdbHarness.CreateAsync();
        var type = await AssetCmdbHarness.AddTypeAsync(harness);
        await AssetCmdbHarness.AddAssetAsync(harness, type, "Laptop 1", asset => asset.ExternalKeys = [new AssetExternalKey { Source = "Rmm", Key = "dev-1" }]);

        // Act
        var errors = await harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<AssetManager>();
            var other = await manager.NewAsync();

            other.Name = "Laptop 2";
            other.AssetTypeId = type.ItemId;
            other.ExternalKeys = [new AssetExternalKey { Source = "Rmm", Key = "dev-1" }];

            return (await manager.ValidateAsync(other)).Errors.Select(error => error.ErrorMessage).ToList();
        }, commit: false);
        var found = await harness.RunAsync(services => services.GetRequiredService<AssetStore>().FindByExternalKeyAsync("Rmm", "dev-1", TestContext.Current.CancellationToken), commit: false);

        // Assert
        Assert.Equal(["Another asset has the key dev-1 from Rmm."], errors);
        Assert.Equal("Laptop 1", found.Name);
    }

    [Fact]
    public void ManualEdit_OfDiscoveredAsset_KeepsChangedFields()
    {
        // Arrange
        var asset = new Asset
        {
            Name = "DESKTOP-01",
            Model = "Tower 5",
            ExternalKeys = [new AssetExternalKey { Source = "Rmm", Key = "dev-1" }],
            Attributes = new(StringComparer.OrdinalIgnoreCase) { ["Memory"] = "16 GB" },
        };
        var before = AssetFields.Snapshot(asset);

        // Act
        asset.Name = "Reception desktop";
        asset.Attributes["Memory"] = "32 GB";
        var marked = AssetFields.MarkChanged(before, asset);

        // Assert
        Assert.Equal([AssetFields.Name, AssetFields.Attribute("Memory")], marked);
        Assert.Equal([AssetFields.Name, AssetFields.Attribute("Memory")], asset.ManualFields);
    }

    [Fact]
    public async Task License_RefusesMoreAssetsThanSeats()
    {
        // Arrange
        await using var harness = await AssetCmdbHarness.CreateAsync();
        var type = await AssetCmdbHarness.AddTypeAsync(harness);
        var first = await AssetCmdbHarness.AddAssetAsync(harness, type, "PC 1");
        var second = await AssetCmdbHarness.AddAssetAsync(harness, type, "PC 2");

        // Act
        var errors = await harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<SoftwareLicenseManager>();
            var item = await manager.NewAsync();

            item.Product = "Design tool";
            item.Seats = 1;
            item.AssetIds = [first.ItemId, second.ItemId];

            return (await manager.ValidateAsync(item)).Errors.Select(error => error.ErrorMessage).ToList();
        }, commit: false);

        // Assert
        Assert.Equal(["The license has 1 seats but is installed on 2 assets."], errors);
    }

    private sealed class RecordingExpiryNotifier : IAssetExpiryNotifier
    {
        public List<string> Warranties { get; } = [];

        public List<string> Licenses { get; } = [];

        public Task WarrantyExpiringAsync(Asset asset, CancellationToken cancellationToken = default)
        {
            Warranties.Add(asset.Name);

            return Task.CompletedTask;
        }

        public Task LicenseExpiringAsync(SoftwareLicense license, CancellationToken cancellationToken = default)
        {
            Licenses.Add($"{license.Product} {license.ExpiresOn:O}");

            return Task.CompletedTask;
        }
    }
}
