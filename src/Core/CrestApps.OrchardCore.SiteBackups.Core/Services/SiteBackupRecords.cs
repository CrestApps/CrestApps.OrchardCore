using CrestApps.OrchardCore.SiteBackups.Core.Indexes;
using CrestApps.OrchardCore.SiteBackups.Models;
using CrestApps.OrchardCore.WorkQueues;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.SiteBackups.Core.Services;

/// <summary>
/// Reads and writes the records of backups in the tenant's database.
/// </summary>
public sealed class SiteBackupRecords
{
    private const string Collection = SiteBackupsConstants.CollectionName;
    private const int ChunkSize = 200;

    private readonly ISession _session;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteBackupRecords"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    public SiteBackupRecords(ISession session)
    {
        _session = session;
    }

    /// <summary>
    /// Finds a backup.
    /// </summary>
    /// <param name="backupId">The backup.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The backup, or <see langword="null"/>.</returns>
    public Task<SiteBackup> FindAsync(string backupId, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(backupId)
            ? Task.FromResult<SiteBackup>(null)
            : _session.Query<SiteBackup, SiteBackupIndex>(index => index.ItemId == backupId, Collection).FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    /// Finds the backup of a site that waits or is being taken.
    /// </summary>
    /// <param name="siteId">The site.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The backup, or <see langword="null"/>.</returns>
    public Task<SiteBackup> FindOpenAsync(string siteId, CancellationToken cancellationToken = default)
        => _session
            .Query<SiteBackup, SiteBackupIndex>(index => index.SiteId == siteId && (index.Status == LeasedWorkItemStatus.Pending || index.Status == LeasedWorkItemStatus.Claimed), Collection)
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    /// Gets whether any site has a complete backup.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns><see langword="true"/> when the store holds at least one.</returns>
    public async Task<bool> AnyCompleteAsync(CancellationToken cancellationToken = default)
        => await _session.QueryIndex<SiteBackupIndex>(index => index.Status == LeasedWorkItemStatus.Completed, Collection).FirstOrDefaultAsync(cancellationToken) is not null;

    /// <summary>
    /// Saves what was changed so far.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task that ends when it is saved.</returns>
    public Task SaveChangesAsync(CancellationToken cancellationToken = default)
        => _session.SaveChangesAsync(cancellationToken);

    /// <summary>
    /// Gets some backups.
    /// </summary>
    /// <param name="backupIds">The backups.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The backups that are there.</returns>
    public async Task<IReadOnlyList<SiteBackup>> GetAsync(IReadOnlyCollection<string> backupIds, CancellationToken cancellationToken = default)
    {
        var backups = new List<SiteBackup>();

        foreach (var ids in backupIds.Chunk(ChunkSize))
        {
            backups.AddRange(await _session.Query<SiteBackup, SiteBackupIndex>(index => index.ItemId.IsIn(ids), Collection).ListAsync(cancellationToken));
        }

        return backups;
    }

    /// <summary>
    /// Lists one page of the backups of a site, newest first.
    /// </summary>
    /// <param name="siteId">The site.</param>
    /// <param name="page">The page, from 1.</param>
    /// <param name="pageSize">How many a page has.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The page and how many there are in all.</returns>
    public async Task<(IReadOnlyList<SiteBackup> Backups, int TotalCount)> PageAsync(string siteId, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var query = _session.Query<SiteBackup, SiteBackupIndex>(index => index.SiteId == siteId, Collection);
        var count = await query.CountAsync(cancellationToken);
        var backups = await query
            .OrderByDescending(index => index.CreatedUtc)
            .ThenByDescending(index => index.Id)
            .Skip((Math.Max(page, 1) - 1) * pageSize)
            .Take(pageSize)
            .ListAsync(cancellationToken);

        return ([.. backups], count);
    }

    /// <summary>
    /// Lists what the index says about the backups of some sites, or of all. How long backups are kept limits how many
    /// there are.
    /// </summary>
    /// <param name="siteIds">The sites, or <see langword="null"/> for all.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The entries of the index by site.</returns>
    public async Task<ILookup<string, SiteBackupIndex>> ListIndexAsync(IReadOnlyCollection<string> siteIds = null, CancellationToken cancellationToken = default)
    {
        var entries = new List<SiteBackupIndex>();

        if (siteIds is null)
        {
            entries.AddRange(await _session.QueryIndex<SiteBackupIndex>(collection: Collection).ListAsync(cancellationToken));
        }
        else
        {
            foreach (var ids in siteIds.Chunk(ChunkSize))
            {
                entries.AddRange(await _session.QueryIndex<SiteBackupIndex>(index => index.SiteId.IsIn(ids), Collection).ListAsync(cancellationToken));
            }
        }

        return entries.ToLookup(entry => entry.SiteId, StringComparer.Ordinal);
    }

    /// <summary>
    /// Saves a record that is not in the queue.
    /// </summary>
    /// <param name="backup">The backup.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task that ends when it is part of the session.</returns>
    public Task SaveAsync(SiteBackup backup, CancellationToken cancellationToken = default)
        => _session.SaveAsync(backup, collection: Collection, cancellationToken: cancellationToken);

    /// <summary>
    /// Deletes the records of some backups.
    /// </summary>
    /// <param name="backupIds">The backups.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task that ends when they are out of the session.</returns>
    public async Task DeleteAsync(IReadOnlyCollection<string> backupIds, CancellationToken cancellationToken = default)
    {
        foreach (var backup in await GetAsync(backupIds, cancellationToken))
        {
            _session.Delete(backup, Collection);
        }
    }
}
