using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Assets.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Assets.Services;

/// <summary>
/// Another system that knows the devices of the business and its customers, such as a remote monitoring tool. The
/// discovery run asks each source for its devices and keeps one asset per device, matched by the source's
/// <see cref="Name"/> and the device's <see cref="DiscoveredAsset.Key"/>. Register one with
/// <see cref="AssetDiscoveryServiceCollectionExtensions.AddAssetDiscoverySource{TSource}"/>.
/// </summary>
public interface IAssetDiscoverySource
{
    /// <summary>
    /// Gets the source's name, kept as the <see cref="AssetExternalKey.Source"/> of the assets it finds; it never changes.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Gets what people see.
    /// </summary>
    [JsonIgnore]
    LocalizationSource DisplayName { get; }

    /// <summary>
    /// Lists the devices the source knows now.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The devices.</returns>
    Task<IReadOnlyList<DiscoveredAsset>> DiscoverAsync(CancellationToken cancellationToken = default);
}
