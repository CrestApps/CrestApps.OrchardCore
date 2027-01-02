using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Assets.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Locking.Distributed;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.Core.Services;

/// <summary>
/// The default <see cref="IAssetDiscoveryService"/>: one asset per source and key, found through the external key
/// index under a lock on the key, so two runs that find the same device create it once. A device no asset knows by its
/// key yet is matched by its serial number to the one asset of its owner, or of no customer, that has it, from the same
/// maker and with no key of the source, such as a device delivered to a customer that later gets a monitoring agent, so
/// it doesn't become a second asset. Another customer's asset is never matched by serial number: makers reuse them, and
/// the asset would move to the device's owner. Values kept by hand are never overwritten, and an asset whose values
/// already match is not saved, so a second upsert of the same device changes nothing.
/// </summary>
public sealed class AssetDiscoveryService : IAssetDiscoveryService
{
    // A serial number this many assets of one owner share is a placeholder, such as "To be filled by O.E.M.".
    private const int MaxSerialNumberMatches = 50;

    private static readonly char[] _makerSeparators = [' ', '.', ',', '-', '_', '/', '(', ')'];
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

            if (asset is null && await FindBySerialNumberAsync(source, key, device, cancellationToken) is { } matched)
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
    // or with several (a serial number typed twice), the device makes an asset of its own. Only an asset of the device's
    // owner, or of no customer, is a match. A device whose owner isn't known yet matches no customer's asset either: with
    // its key on that asset, the next run would move it once the device's owner is known.
    private async Task<Asset> FindBySerialNumberAsync(string source, string key, DiscoveredAsset device, CancellationToken cancellationToken)
    {
        var owned = await _store.ListBySerialNumberAsync(device.SerialNumber, device.OwnerKind ?? AssetOwnerKind.Internal, device.OwnerId, MaxSerialNumberMatches, cancellationToken);

        if (owned.Count == MaxSerialNumberMatches)
        {
            return null;
        }

        var candidates = owned.Where(asset => IsSameMaker(asset.Manufacturer, device.Manufacturer)).ToArray();

        if (candidates.Length != 1 || candidates[0].ExternalKeys?.Any(existing => string.Equals(existing.Source, source, StringComparison.Ordinal)) == true)
        {
            return null;
        }

        var asset = candidates[0];

        asset.ExternalKeys ??= [];
        asset.ExternalKeys.Add(new AssetExternalKey { Source = source, Key = key });

        return asset;
    }

    // Whether two maker names can be the same maker. A name left out disagrees with none (a delivered unit has no maker),
    // and the shorter name decides, so "Dell" is "DELL Inc.".
    private static bool IsSameMaker(string first, string second)
        => Words(first).Zip(Words(second)).All(words => string.Equals(words.First, words.Second, StringComparison.OrdinalIgnoreCase));

    private static string[] Words(string maker)
        => (maker ?? string.Empty).Split(_makerSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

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
