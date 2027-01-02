using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Assets.Models;
using Microsoft.Extensions.DependencyInjection;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Tests.Assets;

/// <summary>
/// Life cycle, keys and licenses: an external key names one asset; a person's edit of a discovered asset keeps the
/// fields they changed; a license can't be installed on more assets than its seats.
/// </summary>
public sealed class AssetLifecycleTests
{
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
}
