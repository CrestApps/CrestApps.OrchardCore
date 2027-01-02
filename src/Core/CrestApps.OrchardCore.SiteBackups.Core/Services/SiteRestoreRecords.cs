using CrestApps.OrchardCore.SiteBackups.Core.Indexes;
using CrestApps.OrchardCore.SiteBackups.Models;
using CrestApps.OrchardCore.WorkQueues;
using YesSql;

namespace CrestApps.OrchardCore.SiteBackups.Core.Services;

/// <summary>
/// Reads the records of restores in the tenant's database.
/// </summary>
public sealed class SiteRestoreRecords
{
    private const string Collection = SiteBackupsConstants.RestoreCollectionName;

    private readonly ISession _session;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteRestoreRecords"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    public SiteRestoreRecords(ISession session)
    {
        _session = session;
    }

    /// <summary>
    /// Finds the restore of a site that waits or is being done, trials included.
    /// </summary>
    /// <param name="siteId">The site.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The restore, or <see langword="null"/>.</returns>
    public Task<SiteRestore> FindOpenAsync(string siteId, CancellationToken cancellationToken = default)
        => _session
            .Query<SiteRestore, SiteRestoreIndex>(index => index.SiteId == siteId && (index.Status == LeasedWorkItemStatus.Pending || index.Status == LeasedWorkItemStatus.Claimed), Collection)
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    /// Finds the newest restore of a site that ended. Trials don't count.
    /// </summary>
    /// <param name="siteId">The site.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The restore, or <see langword="null"/>.</returns>
    public Task<SiteRestore> FindNewestAsync(string siteId, CancellationToken cancellationToken = default)
        => _session
            .Query<SiteRestore, SiteRestoreIndex>(
                index => index.SiteId == siteId && index.Kind != SiteRestoreKind.Drill && index.Status != LeasedWorkItemStatus.Pending && index.Status != LeasedWorkItemStatus.Claimed,
                Collection)
            .OrderByDescending(index => index.CreatedUtc)
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    /// Finds the newest trial.
    /// </summary>
    /// <param name="ended">Whether only one that ended counts.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The trial, or <see langword="null"/>.</returns>
    public Task<SiteRestore> FindNewestDrillAsync(bool ended, CancellationToken cancellationToken = default)
    {
        var query = _session.Query<SiteRestore, SiteRestoreIndex>(index => index.Kind == SiteRestoreKind.Drill, Collection);

        if (ended)
        {
            query = query.Where(index => index.Status != LeasedWorkItemStatus.Pending && index.Status != LeasedWorkItemStatus.Claimed);
        }

        return query.OrderByDescending(index => index.CreatedUtc).FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// Saves what was changed so far.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task that ends when it is saved.</returns>
    public Task SaveChangesAsync(CancellationToken cancellationToken = default)
        => _session.SaveChangesAsync(cancellationToken);
}
