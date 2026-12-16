using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Assets.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Locking.Distributed;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.Core.Services;

/// <summary>
/// The default <see cref="IAssetDiscoveryService"/>: one asset per source and key, found through the external key
/// index under a lock on the key, so two runs that find the same device create it once. A device no asset knows by its
/// key yet is matched by its serial number to the one asset that has it and no key of the source, such as a device
/// delivered to a customer that later gets a monitoring agent, so it doesn't become a second asset. Values kept by hand
/// are never overwritten, and an asset whose values already match is not saved, so a second upsert of the same device
/// changes nothing.
/// </summary>
public sealed class AssetDiscoveryService : IAssetDiscoveryService
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromSeconds(30);

    private readonly AssetStore _store;
    private readonly AssetManager _manager;
    private readonly IDistributedLock _distributedLock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AssetDiscoveryService"/> class.
    /// </summary>
    /// <param name="store">The asset store.</param>
    /// <param name="manager">The asset manager.</param>
    /// <param name="distributedLock">The distributed lock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AssetDiscoveryService(AssetStore store, AssetManager manager, IDistributedLock distributedLock, IStringLocalizer<AssetDiscoveryService> stringLocalizer)
    {
        _store = store;
        _manager = manager;
        _distributedLock = distributedLock;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<AssetDiscoveryResult> UpsertAsync(string source, DiscoveredAsset device, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(device);

        if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(device.Key))
        {
            return Refused(S["A discovered device needs its source and its key."]);
        }

        source = source.Trim();
        var key = device.Key.Trim();
        var (locker, locked) = await _distributedLock.TryAcquireLockAsync($"ASSET_DISCOVERY_{source}_{key}", _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return Refused(S["The device {0} is being updated by another run.", key]);
        }

        await using (locker)
        {
            var asset = await _store.FindByExternalKeyAsync(source, key, cancellationToken);
            var linked = false;

            if (asset is null && await FindBySerialNumberAsync(source, key, device.SerialNumber, cancellationToken) is { } matched)
            {
                asset = matched;
                linked = true;
            }

            if (asset is null)
            {
                if (string.IsNullOrEmpty(device.AssetTypeId))
                {
                    return Refused(S["A new device needs an asset type."]);
                }

                asset = await _manager.NewAsync(cancellationToken: cancellationToken);
                asset.AssetTypeId = device.AssetTypeId;
                asset.Name = device.Name ?? key;
                asset.ExternalKeys = [new AssetExternalKey { Source = source, Key = key }];
                Apply(asset, device);

                var validation = await _manager.ValidateAsync(asset, cancellationToken);

                if (!validation.Succeeded)
                {
                    return new AssetDiscoveryResult(AssetDiscoveryOutcome.Refused, null, [.. validation.Errors.Select(error => error.ErrorMessage)]);
                }

                await _manager.CreateAsync(asset, cancellationToken);

                return new AssetDiscoveryResult(AssetDiscoveryOutcome.Created, asset.ItemId, []);
            }

            if (!Apply(asset, device) && !linked)
            {
                return new AssetDiscoveryResult(AssetDiscoveryOutcome.Unchanged, asset.ItemId, []);
            }

            var result = await _manager.ValidateAsync(asset, cancellationToken);

            if (!result.Succeeded)
            {
                return new AssetDiscoveryResult(AssetDiscoveryOutcome.Refused, asset.ItemId, [.. result.Errors.Select(error => error.ErrorMessage)]);
            }

            await _manager.UpdateAsync(asset, cancellationToken: cancellationToken);

            return new AssetDiscoveryResult(AssetDiscoveryOutcome.Updated, asset.ItemId, []);
        }
    }

    // The one asset with the device's serial number that the source doesn't know yet takes the device's key; with none,
    // or with several (a serial number typed twice), the device makes an asset of its own.
    private async Task<Asset> FindBySerialNumberAsync(string source, string key, string serialNumber, CancellationToken cancellationToken)
    {
        var candidates = await _store.ListBySerialNumberAsync(serialNumber, 2, cancellationToken);

        if (candidates.Count != 1 || candidates[0].ExternalKeys?.Any(existing => string.Equals(existing.Source, source, StringComparison.Ordinal)) == true)
        {
            return null;
        }

        var asset = candidates[0];

        asset.ExternalKeys ??= [];
        asset.ExternalKeys.Add(new AssetExternalKey { Source = source, Key = key });

        return asset;
    }

    /// <summary>
    /// Writes the reported values a person didn't keep by hand.
    /// </summary>
    /// <param name="asset">The asset.</param>
    /// <param name="device">The device.</param>
    /// <returns><see langword="true"/> when a value changed.</returns>
    public static bool Apply(Asset asset, DiscoveredAsset device)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(device);

        var changed = false;

        void Set<T>(string field, T reported, T current, Action<T> write)
        {
            if (reported is null || AssetFields.IsManual(asset, field) || EqualityComparer<T>.Default.Equals(reported, current))
            {
                return;
            }

            write(reported);
            changed = true;
        }

        Set(AssetFields.Name, device.Name, asset.Name, value => asset.Name = value);
        Set(AssetFields.SerialNumber, device.SerialNumber, asset.SerialNumber, value => asset.SerialNumber = value);
        Set(AssetFields.Manufacturer, device.Manufacturer, asset.Manufacturer, value => asset.Manufacturer = value);
        Set(AssetFields.Model, device.Model, asset.Model, value => asset.Model = value);
        Set(AssetFields.Status, device.Status, asset.Status, value => asset.Status = value.Value);
        Set(AssetFields.LifecycleState, device.LifecycleState, asset.LifecycleState, value => asset.LifecycleState = value);

        if (device.OwnerKind is { } ownerKind && !AssetFields.IsManual(asset, AssetFields.Owner) && (asset.OwnerKind != ownerKind || asset.OwnerId != device.OwnerId))
        {
            asset.OwnerKind = ownerKind;
            asset.OwnerId = ownerKind == AssetOwnerKind.Internal ? null : device.OwnerId;
            changed = true;
        }

        asset.Attributes ??= new(StringComparer.OrdinalIgnoreCase);

        foreach (var (name, value) in device.Attributes ?? [])
        {
            if (string.IsNullOrWhiteSpace(name) || value is null || AssetFields.IsManual(asset, AssetFields.Attribute(name)))
            {
                continue;
            }

            if (!asset.Attributes.TryGetValue(name, out var current) || current != value)
            {
                asset.Attributes[name] = value;
                changed = true;
            }
        }

        return changed;
    }

    private static AssetDiscoveryResult Refused(string reason)
        => new(AssetDiscoveryOutcome.Refused, null, [reason]);
}
