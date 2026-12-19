using CrestApps.OrchardCore.Assets;
using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Integrations.Rmm.Core.Services;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using CrestApps.OrchardCore.Integrations.Rmm.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Integrations.Rmm.Services;

/// <summary>
/// Links an alert's ticket to the asset its device became, with the <c>AffectsAsset</c> link kind.
/// </summary>
internal sealed class RmmAlertAssetLinker : IRmmObserver
{
    private readonly AssetStore _assets;
    private readonly RmmConnectionStore _connections;
    private readonly RmmDeviceStore _devices;
    private readonly ITicketService _tickets;
    private readonly ILogger _logger;

    public RmmAlertAssetLinker(AssetStore assets, RmmConnectionStore connections, RmmDeviceStore devices, ITicketService tickets, ILogger<RmmAlertAssetLinker> logger)
    {
        _assets = assets;
        _connections = connections;
        _devices = devices;
        _tickets = tickets;
        _logger = logger;
    }

    public async Task AlertRaisedAsync(RmmAlert alert, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(alert.TicketId) || string.IsNullOrEmpty(alert.ExternalDeviceId)
            || await _connections.FindByIdAsync(alert.ConnectionId, cancellationToken) is not { } connection)
        {
            return;
        }

        var device = await _devices.FindAsync(connection.ItemId, alert.ExternalDeviceId, cancellationToken);
        var asset = await _assets.FindByExternalKeyAsync(RmmConstants.AssetSourceName, RmmAssetDiscoverySource.ToAsset(connection, device ?? new RmmDevice { ExternalId = alert.ExternalDeviceId }).Key, cancellationToken);

        if (asset is null)
        {
            return;
        }

        var result = await _tickets.LinkAsync(alert.TicketId, new RecordRef(AssetsConstants.RecordKind, asset.ItemId), TicketsCmdbConstants.LinkKinds.AffectsAsset, TicketActor.Site, cancellationToken);

        if (!result.Succeeded && _logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation("The ticket of an RMM alert could not be linked to its asset: {Errors}", string.Join(" ", result.Errors));
        }
    }
}
