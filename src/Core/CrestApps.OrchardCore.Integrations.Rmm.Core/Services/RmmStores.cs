using CrestApps.OrchardCore.Integrations.Rmm.Core.Indexes;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Integrations.Rmm.Core.Services;

/// <summary>
/// Keeps RMM connections.
/// </summary>
public sealed class RmmConnectionStore : DocumentCatalog<RmmConnection, RmmConnectionIndex>
{
    /// <summary>Initializes a new instance of the <see cref="RmmConnectionStore"/> class.</summary>
    public RmmConnectionStore(ISession session)
        : base(session)
    {
        CollectionName = RmmConstants.CollectionName;
    }

    /// <summary>
    /// Lists the connections that are on.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The connections.</returns>
    public async Task<IReadOnlyList<RmmConnection>> ListEnabledAsync(CancellationToken cancellationToken = default)
        => await LoadedAsync(await Session.Query<RmmConnection, RmmConnectionIndex>(index => index.Enabled, collection: CollectionName)
            .OrderBy(index => index.Name)
            .ListAsync(cancellationToken));
}

/// <summary>
/// Keeps account mappings.
/// </summary>
public sealed class RmmAccountMappingStore : DocumentCatalog<RmmAccountMapping, RmmAccountMappingIndex>
{
    /// <summary>Initializes a new instance of the <see cref="RmmAccountMappingStore"/> class.</summary>
    public RmmAccountMappingStore(ISession session)
        : base(session)
    {
        CollectionName = RmmConstants.CollectionName;
    }

    /// <summary>
    /// Finds the mapping of an organization.
    /// </summary>
    /// <param name="connectionId">The connection.</param>
    /// <param name="externalOrganizationId">The organization's id in the tool.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The mapping, or <see langword="null"/>.</returns>
    public async Task<RmmAccountMapping> FindAsync(string connectionId, string externalOrganizationId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(connectionId) || string.IsNullOrEmpty(externalOrganizationId))
        {
            return null;
        }

        var key = RmmIndexing.Cut(externalOrganizationId, RmmIndexing.ExternalIdLength);
        var mapping = await Session.Query<RmmAccountMapping, RmmAccountMappingIndex>(index => index.ConnectionId == connectionId && index.ExternalOrganizationId == key, collection: CollectionName)
            .FirstOrDefaultAsync(cancellationToken);

        return mapping is null ? null : await LoadedAsync(mapping);
    }

    /// <summary>
    /// Lists a connection's mappings.
    /// </summary>
    /// <param name="connectionId">The connection.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The mappings.</returns>
    public async Task<IReadOnlyList<RmmAccountMapping>> ListByConnectionAsync(string connectionId, CancellationToken cancellationToken = default)
        => await LoadedAsync(await Session.Query<RmmAccountMapping, RmmAccountMappingIndex>(index => index.ConnectionId == connectionId, collection: CollectionName)
            .ListAsync(cancellationToken));
}

/// <summary>
/// Keeps RMM alerts.
/// </summary>
public sealed class RmmAlertStore : DocumentCatalog<RmmAlert, RmmAlertIndex>
{
    /// <summary>Initializes a new instance of the <see cref="RmmAlertStore"/> class.</summary>
    public RmmAlertStore(ISession session)
        : base(session)
    {
        CollectionName = RmmConstants.CollectionName;
    }

    /// <summary>
    /// Finds the open alert with a key.
    /// </summary>
    /// <param name="connectionId">The connection.</param>
    /// <param name="alertKey">The alert key.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The alert, or <see langword="null"/>.</returns>
    public async Task<RmmAlert> FindOpenAsync(string connectionId, string alertKey, CancellationToken cancellationToken = default)
    {
        var key = RmmIndexing.Cut(alertKey, RmmIndexing.ExternalIdLength);
        var open = nameof(RmmAlertStatus.Open);
        var alert = await Session.Query<RmmAlert, RmmAlertIndex>(index => index.ConnectionId == connectionId && index.AlertKey == key && index.Status == open, collection: CollectionName)
            .FirstOrDefaultAsync(cancellationToken);

        return alert is null ? null : await LoadedAsync(alert);
    }

    /// <summary>
    /// Lists alerts, the latest raised first.
    /// </summary>
    /// <param name="connectionId">The connection, or <see langword="null"/> for every connection.</param>
    /// <param name="status">The status, or <see langword="null"/> for both.</param>
    /// <param name="skip">How many to skip.</param>
    /// <param name="take">How many to list.</param>
    /// <param name="search">Words of the alert's title, its device's name, its key or its severity; empty for every alert.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The page and how many match.</returns>
    public async Task<(IReadOnlyList<RmmAlert> Alerts, int Count)> PageAsync(string connectionId, RmmAlertStatus? status, int skip, int take, string search = null, CancellationToken cancellationToken = default)
    {
        var query = Session.Query<RmmAlert, RmmAlertIndex>(collection: CollectionName);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var text = search.Trim();
            query = query.Where(index => index.Title.Contains(text) || index.DeviceName.Contains(text) || index.AlertKey.Contains(text) || index.Severity.Contains(text));
        }

        if (!string.IsNullOrEmpty(connectionId))
        {
            query = query.Where(index => index.ConnectionId == connectionId);
        }

        if (status is { } chosen)
        {
            var name = chosen.ToString();
            query = query.Where(index => index.Status == name);
        }

        var count = await query.CountAsync(cancellationToken);
        var alerts = await query.OrderByDescending(index => index.RaisedUtc).Skip(skip).Take(take).ListAsync(cancellationToken);

        return (await LoadedAsync(alerts), count);
    }
}

/// <summary>
/// Keeps RMM devices.
/// </summary>
public sealed class RmmDeviceStore : DocumentCatalog<RmmDevice, RmmDeviceIndex>
{
    /// <summary>Initializes a new instance of the <see cref="RmmDeviceStore"/> class.</summary>
    public RmmDeviceStore(ISession session)
        : base(session)
    {
        CollectionName = RmmConstants.CollectionName;
    }

    /// <summary>
    /// Lists a connection's devices.
    /// </summary>
    /// <param name="connectionId">The connection.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The devices.</returns>
    public async Task<IReadOnlyList<RmmDevice>> ListByConnectionAsync(string connectionId, CancellationToken cancellationToken = default)
        => await LoadedAsync(await Session.Query<RmmDevice, RmmDeviceIndex>(index => index.ConnectionId == connectionId, collection: CollectionName)
            .ListAsync(cancellationToken));

    /// <summary>
    /// Finds a device by its id in the tool.
    /// </summary>
    /// <param name="connectionId">The connection.</param>
    /// <param name="externalId">The device's id in the tool.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The device, or <see langword="null"/>.</returns>
    public async Task<RmmDevice> FindAsync(string connectionId, string externalId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(connectionId) || string.IsNullOrEmpty(externalId))
        {
            return null;
        }

        var key = RmmIndexing.Cut(externalId, RmmIndexing.ExternalIdLength);
        var device = await Session.Query<RmmDevice, RmmDeviceIndex>(index => index.ConnectionId == connectionId && index.ExternalId == key, collection: CollectionName)
            .FirstOrDefaultAsync(cancellationToken);

        return device is null ? null : await LoadedAsync(device);
    }

    /// <summary>
    /// Counts an account's devices the tools still list.
    /// </summary>
    /// <param name="accountId">The account.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The count.</returns>
    public Task<int> CountActiveAsync(string accountId, CancellationToken cancellationToken = default)
        => Session.QueryIndex<RmmDeviceIndex>(index => index.AccountId == accountId && index.Active, collection: CollectionName).CountAsync(cancellationToken);
}
