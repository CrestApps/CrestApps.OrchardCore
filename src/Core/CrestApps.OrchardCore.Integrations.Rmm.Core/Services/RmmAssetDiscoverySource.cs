using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Assets.Services;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using CrestApps.OrchardCore.Integrations.Rmm.Services;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Integrations.Rmm.Core.Services;

/// <summary>
/// RMM devices as an asset discovery source: each run syncs every connection that is on and hands its devices to
/// Assets, owned by their mapped account.
/// </summary>
public sealed class RmmAssetDiscoverySource : IAssetDiscoverySource
{
    private static readonly LocalizationSource _displayName = LocalizationSource.Create<RmmAssetDiscoverySource>("RMM devices");

    private readonly RmmConnectionStore _connections;
    private readonly IRmmSyncService _sync;

    /// <summary>
    /// Initializes a new instance of the <see cref="RmmAssetDiscoverySource"/> class.
    /// </summary>
    public RmmAssetDiscoverySource(RmmConnectionStore connections, IRmmSyncService sync)
    {
        _connections = connections;
        _sync = sync;
    }

    /// <inheritdoc/>
    public string Name => RmmConstants.AssetSourceName;

    /// <inheritdoc/>
    [JsonIgnore]
    public LocalizationSource DisplayName => _displayName;

    /// <inheritdoc/>
    public async Task<IReadOnlyList<DiscoveredAsset>> DiscoverAsync(CancellationToken cancellationToken = default)
    {
        var assets = new List<DiscoveredAsset>();

        foreach (var connection in await _connections.ListEnabledAsync(cancellationToken))
        {
            var result = await _sync.SyncAsync(connection, cancellationToken);

            assets.AddRange(result.Devices.Select(device => ToAsset(connection, device)));
        }

        return assets;
    }

    /// <summary>
    /// The asset a device becomes.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="device">The device.</param>
    /// <returns>The discovered asset.</returns>
    public static DiscoveredAsset ToAsset(RmmConnection connection, RmmDevice device)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(device);

        var asset = new DiscoveredAsset
        {
            Key = connection.ItemId + ":" + device.ExternalId,
            AssetTypeId = connection.AssetTypeId,
            Name = device.Name,
            SerialNumber = device.SerialNumber,
            Manufacturer = device.Manufacturer,
            Model = device.Model,
            OwnerKind = device.AccountId is null ? null : AssetOwnerKind.Account,
            OwnerId = device.AccountId,
        };

        asset.Attributes["RmmConnection"] = connection.Name;
        asset.Attributes["RmmDeviceId"] = device.ExternalId;

        if (!string.IsNullOrEmpty(device.OperatingSystem))
        {
            asset.Attributes["OperatingSystem"] = device.OperatingSystem;
        }

        if (!string.IsNullOrEmpty(device.DeviceClass))
        {
            asset.Attributes["DeviceClass"] = device.DeviceClass;
        }

        return asset;
    }
}
