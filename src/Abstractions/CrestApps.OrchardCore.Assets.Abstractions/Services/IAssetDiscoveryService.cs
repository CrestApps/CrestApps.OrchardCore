using CrestApps.OrchardCore.Assets.Models;

namespace CrestApps.OrchardCore.Assets.Services;

/// <summary>
/// Keeps assets up to date from discovery sources.
/// </summary>
public interface IAssetDiscoveryService
{
    /// <summary>
    /// Creates or updates the asset of a device, matched by the source and the device's key, under a lock on the key.
    /// A value a person set by hand (<see cref="Asset.ManualFields"/>) is never overwritten; an asset whose values
    /// already match is not saved. A device no asset has the key of takes the one asset with its serial number that belongs
    /// to its owner or to no customer, unless their makers differ; else it becomes a new asset.
    /// </summary>
    /// <param name="source">The source's name.</param>
    /// <param name="device">The device.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What it did.</returns>
    Task<AssetDiscoveryResult> UpsertAsync(string source, DiscoveredAsset device, CancellationToken cancellationToken = default);
}
