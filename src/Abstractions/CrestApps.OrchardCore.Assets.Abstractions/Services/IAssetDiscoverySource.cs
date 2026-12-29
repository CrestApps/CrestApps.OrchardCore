using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Assets.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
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

/// <summary>
/// A device as a discovery source reports it. A value left <see langword="null"/> is not reported and leaves the
/// asset's value as it is.
/// </summary>
public sealed class DiscoveredAsset
{
    /// <summary>
    /// Gets or sets the device's key in the source, such as its device id.
    /// </summary>
    public string Key { get; set; }

    /// <summary>
    /// Gets or sets the asset type a new asset gets; required to create one.
    /// </summary>
    public string AssetTypeId { get; set; }

    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the serial number.
    /// </summary>
    public string SerialNumber { get; set; }

    /// <summary>
    /// Gets or sets the manufacturer.
    /// </summary>
    public string Manufacturer { get; set; }

    /// <summary>
    /// Gets or sets the model.
    /// </summary>
    public string Model { get; set; }

    /// <summary>
    /// Gets or sets the kind of owner, with <see cref="OwnerId"/>.
    /// </summary>
    public AssetOwnerKind? OwnerKind { get; set; }

    /// <summary>
    /// Gets or sets the owner, such as the account the device was found at.
    /// </summary>
    public string OwnerId { get; set; }

    /// <summary>
    /// Gets or sets the state.
    /// </summary>
    public AssetStatus? Status { get; set; }

    /// <summary>
    /// Gets or sets the life cycle state.
    /// </summary>
    public AssetLifecycleState? LifecycleState { get; set; }

    /// <summary>
    /// Gets or sets values of the type's attributes, by name.
    /// </summary>
    public Dictionary<string, string> Attributes { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// What a discovery upsert did.
/// </summary>
public enum AssetDiscoveryOutcome
{
    /// <summary>
    /// A new asset was created for the device.
    /// </summary>
    Created,

    /// <summary>
    /// The device's asset was changed.
    /// </summary>
    Updated,

    /// <summary>
    /// The device's asset already had every reported value, or kept them by hand.
    /// </summary>
    Unchanged,

    /// <summary>
    /// The device was refused, such as a new device without an asset type.
    /// </summary>
    Refused,
}

/// <summary>
/// The result of a discovery upsert.
/// </summary>
/// <param name="Outcome">What it did.</param>
/// <param name="AssetId">The device's asset, when there is one.</param>
/// <param name="Errors">Why it was refused.</param>
public sealed record AssetDiscoveryResult(AssetDiscoveryOutcome Outcome, string AssetId, IReadOnlyList<string> Errors);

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

/// <summary>
/// Registers discovery sources.
/// </summary>
public static class AssetDiscoveryServiceCollectionExtensions
{
    /// <summary>
    /// Registers a discovery source, which the discovery run reads.
    /// </summary>
    /// <typeparam name="TSource">The source.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddAssetDiscoverySource<TSource>(this IServiceCollection services)
        where TSource : class, IAssetDiscoverySource
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAssetDiscoverySource, TSource>());

        return services;
    }
}
