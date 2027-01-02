using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using CrestApps.OrchardCore.Integrations.Rmm.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Integrations.Rmm.Core.Services;

/// <summary>
/// Syncs a connection's devices through its provider: a device record each, mapped to its organization's account; the
/// devices the tool no longer lists are kept as inactive. Each organization nobody mapped opens one ticket on the
/// connection's triage desk (an alert keyed by the organization), which clears once someone maps it. A sync holds a
/// lock named by its connection, reads the devices after taking it and commits them before letting it go, so two syncs
/// of a connection at once (a click during the scheduled run) never store a device twice; a device stored twice before
/// is kept once, the copies set inactive so they are no longer counted.
/// </summary>
public sealed class DefaultRmmSyncService : IRmmSyncService
{
    /// <summary>The prefix of the alert key that asks for an organization's mapping.</summary>
    public const string UnmappedAlertPrefix = "unmapped-organization:";

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(15);

    private readonly IEnumerable<IRmmProvider> _providers;
    private readonly RmmDeviceStore _devices;
    private readonly RmmAccountMappingStore _mappings;
    private readonly RmmConnectionStore _connections;
    private readonly IRmmAlertService _alerts;
    private readonly IEnumerable<IRmmObserver> _observers;
    private readonly IServiceProvider _services;
    private readonly IDistributedLock _distributedLock;
    private readonly ISession _session;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultRmmSyncService"/> class.
    /// </summary>
    public DefaultRmmSyncService(
        IEnumerable<IRmmProvider> providers,
        RmmDeviceStore devices,
        RmmAccountMappingStore mappings,
        RmmConnectionStore connections,
        IRmmAlertService alerts,
        IEnumerable<IRmmObserver> observers,
        IServiceProvider services,
        IDistributedLock distributedLock,
        ISession session,
        IClock clock,
        ILogger<DefaultRmmSyncService> logger,
        IStringLocalizer<DefaultRmmSyncService> stringLocalizer)
    {
        _providers = providers;
        _devices = devices;
        _mappings = mappings;
        _connections = connections;
        _alerts = alerts;
        _observers = observers;
        _services = services;
        _distributedLock = distributedLock;
        _session = session;
        _clock = clock;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<RmmSyncResult> SyncAsync(RmmConnection connection, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);

        var (locker, locked) = await _distributedLock.TryAcquireLockAsync($"rmm-sync:{connection.ItemId}", _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return new RmmSyncResult([], 0, S["Another sync of the connection is running; try again when it is done."]);
        }

        RmmSyncResult result;

        await using (locker)
        {
            result = await ReadAsync(connection, cancellationToken);

            // Opening or clearing a mapping ticket commits the session, which forgets the connection it read: saving that
            // copy would insert the connection again, so it is read anew.
            var current = await _connections.FindByIdAsync(connection.ItemId, cancellationToken) ?? connection;

            connection.LastSyncUtc = current.LastSyncUtc = _clock.UtcNow;
            connection.LastSyncError = current.LastSyncError = result.Error;
            await _connections.UpdateAsync(current, cancellationToken);

            // Committed while the lock is held, so the next sync of the connection reads the devices this one stored.
            await _session.SaveChangesAsync(cancellationToken);
        }

        foreach (var observer in _observers)
        {
            await observer.DevicesSyncedAsync(connection, result, cancellationToken);
        }

        return result;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<RmmOrganizationInfo>> ListOrganizationsAsync(RmmConnection connection, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);

        var (provider, context, error) = await ResolveAsync(connection, cancellationToken);

        if (error is not null)
        {
            return [];
        }

        try
        {
            return await provider.ListOrganizationsAsync(context, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogWarning(exception, "The organizations of RMM connection {Connection} could not be listed.", connection.ItemId);

            return [];
        }
    }

    private async Task<RmmSyncResult> ReadAsync(RmmConnection connection, CancellationToken cancellationToken)
    {
        if (!connection.Enabled)
        {
            return new RmmSyncResult([], 0, S["The connection is off."]);
        }

        var (provider, context, error) = await ResolveAsync(connection, cancellationToken);

        if (error is not null)
        {
            return new RmmSyncResult([], 0, error);
        }

        IReadOnlyList<RmmDeviceInfo> listed;

        try
        {
            listed = await provider.ListDevicesAsync(context, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogWarning(exception, "The devices of RMM connection {Connection} could not be listed.", connection.ItemId);

            return new RmmSyncResult([], 0, S["The RMM tool could not be reached, or it did not answer as expected. Check the connection's address and credentials; the details are in the site's log."]);
        }

        var now = _clock.UtcNow;
        var mappings = (await _mappings.ListByConnectionAsync(connection.ItemId, cancellationToken))
            .GroupBy(mapping => mapping.ExternalOrganizationId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var stored = (await _devices.ListByConnectionAsync(connection.ItemId, cancellationToken))
            .Where(device => !string.IsNullOrEmpty(device.ExternalId))
            .GroupBy(device => device.ExternalId, StringComparer.Ordinal)
            .ToList();
        var known = stored.ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

        // A device stored twice by syncs that once ran at the same time is kept once: the copies are no longer counted.
        foreach (var copy in stored.SelectMany(group => group.Skip(1)).Where(device => device.Active))
        {
            copy.Active = false;
            await _devices.UpdateAsync(copy, cancellationToken);
        }

        var synced = new List<RmmDevice>();
        var unmapped = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var info in listed.Where(info => !string.IsNullOrWhiteSpace(info.ExternalId)).DistinctBy(info => info.ExternalId, StringComparer.Ordinal))
        {
            var isNew = !known.TryGetValue(info.ExternalId, out var device);
            device ??= new RmmDevice { ItemId = IdGenerator.GenerateId(), ConnectionId = connection.ItemId, ExternalId = info.ExternalId };

            device.ExternalOrganizationId = info.ExternalOrganizationId;
            device.AccountId = info.ExternalOrganizationId is not null && mappings.TryGetValue(info.ExternalOrganizationId, out var mapping) ? mapping.AccountId : null;
            device.Name = info.Name;
            device.DeviceClass = info.DeviceClass;
            device.SerialNumber = info.SerialNumber;
            device.Manufacturer = info.Manufacturer;
            device.Model = info.Model;
            device.OperatingSystem = info.OperatingSystem;
            device.LastContactUtc = info.LastContactUtc;
            device.SyncedUtc = now;
            device.Active = true;

            if (device.AccountId is null)
            {
                var organization = info.ExternalOrganizationId ?? string.Empty;
                unmapped[organization] = unmapped.GetValueOrDefault(organization) + 1;
            }

            if (isNew)
            {
                await _devices.CreateAsync(device, cancellationToken);
            }
            else
            {
                await _devices.UpdateAsync(device, cancellationToken);
            }

            synced.Add(device);
        }

        // A device the tool no longer lists is kept, but no longer counted.
        var listedIds = synced.Select(device => device.ExternalId).ToHashSet(StringComparer.Ordinal);

        foreach (var gone in known.Values.Where(device => device.Active && !listedIds.Contains(device.ExternalId)))
        {
            gone.Active = false;
            await _devices.UpdateAsync(gone, cancellationToken);
        }

        await AskForMappingsAsync(connection, unmapped, mappings.Keys, cancellationToken);

        return new RmmSyncResult(synced, unmapped.Values.Sum());
    }

    // One triage ticket per organization nobody mapped; once mapped, its alert clears.
    private async Task AskForMappingsAsync(RmmConnection connection, Dictionary<string, int> unmapped, IEnumerable<string> mapped, CancellationToken cancellationToken)
    {
        foreach (var (organization, count) in unmapped)
        {
            await _alerts.HandleAsync(connection, new RmmAlertEvent
            {
                AlertKey = UnmappedAlertPrefix + organization,
                ExternalOrganizationId = organization,
                Severity = "Info",
                Title = S["Map the RMM organization {0} to an account", organization],
                Message = S["{0} devices of the organization {1} in {2} are not mapped to an account, so they are not counted on any agreement.", count, organization, connection.Name],
            }, cancellationToken);
        }

        foreach (var organization in mapped)
        {
            await _alerts.HandleAsync(connection, new RmmAlertEvent { AlertKey = UnmappedAlertPrefix + organization, Cleared = true }, cancellationToken);
        }
    }

    private async Task<(IRmmProvider Provider, DataConnectorContext Context, string Error)> ResolveAsync(RmmConnection connection, CancellationToken cancellationToken)
    {
        var provider = _providers.FirstOrDefault(candidate => string.Equals(candidate.Name, connection.Provider, StringComparison.OrdinalIgnoreCase));

        if (provider is null)
        {
            return (null, null, S["Turn on the {0} provider feature.", connection.Provider]);
        }

        var resolution = await _services.GetService<IDataConnectionResolver>().ResolveForAsync(connection.DataConnectionId, [DataConnectorConstants.Connectors.HttpApi], cancellationToken);

        return resolution.Succeeded ? (provider, resolution.Context, null) : (null, null, resolution.Error);
    }
}
