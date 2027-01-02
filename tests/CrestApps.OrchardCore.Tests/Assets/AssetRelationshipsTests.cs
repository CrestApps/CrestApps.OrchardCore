using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Assets.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Assets;

/// <summary>
/// Relationships between configuration items (WP11-T01): the impact of a failure follows what depends on, runs on, is
/// installed on or sits inside an asset, at most ten relationships deep, and an asset another record links to can't be
/// deleted.
/// </summary>
public sealed class AssetRelationshipsTests
{
    [Fact]
    public async Task Impact_DepthLimited()
    {
        // Arrange: a chain of twelve assets, each depending on the one before it, and a backup that carries no impact.
        await using var harness = await AssetCmdbHarness.CreateAsync();
        var type = await AssetCmdbHarness.AddTypeAsync(harness);
        var chain = new List<Asset>();

        for (var index = 0; index < 12; index++)
        {
            chain.Add(await AssetCmdbHarness.AddAssetAsync(harness, type, $"Node {index:00}"));
        }

        for (var index = 1; index < chain.Count; index++)
        {
            await AssetCmdbHarness.LinkAsync(harness, chain[index], AssetLinkKinds.DependsOn, chain[index - 1]);
        }

        var backup = await AssetCmdbHarness.AddAssetAsync(harness, type, "Backup appliance");
        await AssetCmdbHarness.LinkAsync(harness, chain[0], AssetLinkKinds.BackedUpBy, backup);

        // A cycle back to the start must not list the start or loop.
        await AssetCmdbHarness.LinkAsync(harness, chain[0], AssetLinkKinds.DependsOn, chain[2]);

        // Act
        var full = await harness.RunAsync(services => services.GetRequiredService<IAssetImpactService>().GetImpactAsync(chain[0].ItemId, 99, TestContext.Current.CancellationToken), commit: false);
        var shallow = await harness.RunAsync(services => services.GetRequiredService<IAssetImpactService>().GetImpactAsync(chain[0].ItemId, 3, TestContext.Current.CancellationToken), commit: false);

        // Assert
        Assert.Equal(10, full.Count);
        Assert.Equal(chain.Skip(1).Take(10).Select(asset => asset.ItemId), full.Select(item => item.AssetId));
        Assert.Equal(Enumerable.Range(1, 10), full.Select(item => item.Depth));
        Assert.All(full, item => Assert.Equal(AssetLinkKinds.DependedOnBy, item.Kind));
        Assert.DoesNotContain(full, item => item.AssetId == backup.ItemId || item.AssetId == chain[0].ItemId);
        Assert.Equal(3, shallow.Count);
    }

    [Fact]
    public async Task LinkedCi_CannotBeDeleted()
    {
        // Arrange
        await using var harness = await AssetCmdbHarness.CreateAsync();
        var type = await AssetCmdbHarness.AddTypeAsync(harness);
        var host = await AssetCmdbHarness.AddAssetAsync(harness, type, "Host 1");
        var vm = await AssetCmdbHarness.AddAssetAsync(harness, type, "Mail server");
        var spare = await AssetCmdbHarness.AddAssetAsync(harness, type, "Spare");
        await AssetCmdbHarness.LinkAsync(harness, vm, AssetLinkKinds.RunsOn, host);

        // Act
        var reasons = await harness.RunAsync(async services =>
        {
            var store = services.GetRequiredService<AssetStore>();

            return (await store.GetUsageReasonsAsync(await store.FindByIdAsync(host.ItemId), TestContext.Current.CancellationToken),
                await store.GetUsageReasonsAsync(await store.FindByIdAsync(spare.ItemId), TestContext.Current.CancellationToken));
        }, commit: false);
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<AssetManager>();

            await manager.DeleteAsync(await manager.FindByIdAsync(vm.ItemId));
        }));

        // Assert
        Assert.Equal(["Another record is linked to it."], reasons.Item1);
        Assert.Empty(reasons.Item2);
        Assert.Contains("Mail server", refused.Message, StringComparison.Ordinal);
    }
}
