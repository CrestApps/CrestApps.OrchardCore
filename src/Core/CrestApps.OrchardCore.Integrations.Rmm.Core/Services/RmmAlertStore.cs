using CrestApps.OrchardCore.Integrations.Rmm.Core.Indexes;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;

namespace CrestApps.OrchardCore.Integrations.Rmm.Core.Services;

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
