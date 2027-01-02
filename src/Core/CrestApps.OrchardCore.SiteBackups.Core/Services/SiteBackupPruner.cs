using CrestApps.OrchardCore.SiteBackups.Core.Stores;
using CrestApps.OrchardCore.SiteBackups.Models;
using CrestApps.OrchardCore.SiteBackups.Services;
using CrestApps.OrchardCore.WorkQueues;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.SiteBackups.Core.Services;

/// <summary>
/// Removes the backups that are no longer kept and the content that no backup uses any more, and brings the records in
/// line with the store.
/// </summary>
public sealed class SiteBackupPruner
{
    private static readonly TimeSpan _keepFailures = TimeSpan.FromDays(30);

    private readonly ISiteBackupStore _store;
    private readonly SiteBackupReader _reader;
    private readonly SiteBackupRecords _records;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteBackupPruner"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="reader">Reads the manifests.</param>
    /// <param name="records">The records.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    public SiteBackupPruner(
        ISiteBackupStore store,
        SiteBackupReader reader,
        SiteBackupRecords records,
        IClock clock,
        ILogger<SiteBackupPruner> logger)
    {
        _store = store;
        _reader = reader;
        _records = records;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>
    /// Removes what is no longer kept of a site. Call it only while no backup of the site is being taken by another
    /// server.
    /// </summary>
    /// <param name="siteId">The site.</param>
    /// <param name="retention">How long its backups are kept.</param>
    /// <param name="isSiteThere">Whether the site is still there, so its newest backup is kept however old it is.</param>
    /// <param name="sweep">Whether to look for content nothing uses even when no backup was removed, such as after one that failed.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>How many backups were removed.</returns>
    public async Task<int> PruneAsync(string siteId, SiteBackupRetention retention, bool isSiteThere, bool sweep, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(siteId);
        ArgumentNullException.ThrowIfNull(retention);

        var backups = await _reader.ListAsync(siteId, cancellationToken);
        var expired = retention.ChooseExpired(backups, _clock.UtcNow, isSiteThere);

        foreach (var backup in expired)
        {
            await _store.DeleteAsync(backup.Path, cancellationToken);
        }

        await UpdateRecordsAsync(siteId, [.. backups.Except(expired)], cancellationToken);

        if (sweep || expired.Count > 0)
        {
            await SweepAsync(siteId, cancellationToken);
        }

        return expired.Count;
    }

    /// <summary>
    /// Deletes the content of a site that none of its backups uses.
    /// </summary>
    /// <param name="siteId">The site.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task that ends when it is gone.</returns>
    public async Task SweepAsync(string siteId, CancellationToken cancellationToken = default)
    {
        var used = new HashSet<string>(StringComparer.Ordinal);

        foreach (var backup in await _reader.ListAsync(siteId, cancellationToken))
        {
            SiteBackupManifest manifest;

            try
            {
                manifest = await _reader.ReadManifestAsync(siteId, backup, cancellationToken);
            }
            catch (SiteBackupException exception)
            {
                // What it uses isn't known, so nothing is deleted. It may be readable again with a key that is missing now.
                _logger.LogError(exception, "The backup '{BackupId}' of the site '{SiteId}' can't be read, so the space of removed backups isn't freed.", backup.BackupId, siteId);

                return;
            }

            used.Add(manifest.Database.File.Blob);
            used.UnionWith(manifest.Files.Select(file => file.Blob));
        }

        await foreach (var path in _store.ListAsync(SiteBackupPaths.GetContents(siteId), cancellationToken))
        {
            if (!used.Contains(path[(path.LastIndexOf('/') + 1)..]))
            {
                await _store.DeleteAsync(path, cancellationToken);
            }
        }

        await _store.PurgeIncompleteAsync(SiteBackupPaths.GetSite(siteId), cancellationToken);
    }

    // The store says which backups there are. A record can be missing after the database of this tenant was restored, and a
    // manifest after somebody cleaned up by hand.
    private async Task UpdateRecordsAsync(string siteId, IReadOnlyList<SiteBackupLocation> backups, CancellationToken cancellationToken)
    {
        var entries = (await _records.ListIndexAsync([siteId], cancellationToken))[siteId].ToList();
        var stored = backups.Select(backup => backup.BackupId).ToHashSet(StringComparer.Ordinal);
        var failedBefore = _clock.UtcNow - _keepFailures;

        await _records.DeleteAsync(
            [
                .. entries
                    .Where(entry => entry.Status == LeasedWorkItemStatus.DeadLettered
                        ? entry.CreatedUtc < failedBefore
                        : entry.Status == LeasedWorkItemStatus.Completed && !stored.Contains(entry.ItemId))
                    .Select(entry => entry.ItemId),
            ],
            cancellationToken);

        foreach (var backup in backups.ExceptBy(entries.Select(entry => entry.ItemId), backup => backup.BackupId, StringComparer.Ordinal))
        {
            try
            {
                var record = new SiteBackup
                {
                    ItemId = backup.BackupId,
                    SiteId = siteId,
                    Status = LeasedWorkItemStatus.Completed,
                };
                Describe(record, await _reader.ReadManifestAsync(siteId, backup, cancellationToken));
                record.CreatedUtc = record.TakenUtc.Value;
                record.NextAttemptUtc = record.CreatedUtc;
                await _records.SaveAsync(record, cancellationToken);
            }
            catch (SiteBackupException exception)
            {
                _logger.LogWarning(exception, "The backup '{BackupId}' of the site '{SiteId}' has no record here and can't be read.", backup.BackupId, siteId);
            }
        }
    }

    /// <summary>
    /// Writes what a backup holds to its record.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <param name="manifest">What the backup holds.</param>
    internal static void Describe(SiteBackup record, SiteBackupManifest manifest)
    {
        record.SiteName = manifest.SiteName;
        record.TakenUtc = manifest.TakenUtc;
        record.EndedUtc = manifest.CompletedUtc;
        record.Error = null;
        record.DatabaseSize = manifest.Database.File.Size;
        record.FileCount = manifest.Files.Count;
        record.FilesSize = manifest.Files.Sum(file => file.Size);
        record.MissingFileCount = manifest.MissingFiles.Count;
        record.HasDataProtectionKeys = manifest.HasDataProtectionKeys;
        record.BuildVersion = manifest.BuildVersion;
    }
}
