using CrestApps.OrchardCore.SiteBackups.Core.Encryption;
using CrestApps.OrchardCore.SiteBackups.Core.Indexes;
using CrestApps.OrchardCore.SiteBackups.Core.Stores;
using CrestApps.OrchardCore.SiteBackups.Models;
using CrestApps.OrchardCore.SiteBackups.Services;
using CrestApps.OrchardCore.WorkQueues;
using Microsoft.Extensions.Logging;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.SiteBackups.Core.Services;

/// <summary>
/// The default <see cref="ISiteBackupService"/>.
/// </summary>
public sealed class SiteBackupService : ISiteBackupService
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(1);

    // While content is removed no backup of the site may begin, as it could rely on what is about to go.
    private static readonly TimeSpan _removalLockExpiration = TimeSpan.FromHours(1);

    // A backup that failed is asked for again after this, or after the time between two backups when that is shorter.
    private static readonly TimeSpan _retryAfter = TimeSpan.FromHours(4);

    // The background task looks every few minutes, so a backup asked for a little early stays at its time of the day.
    private static readonly TimeSpan _early = TimeSpan.FromMinutes(5);

    private readonly ILeasedWorkQueue<SiteBackup> _queue;
    private readonly SiteBackupRecords _records;
    private readonly SiteRestoreRecords _restores;
    private readonly SiteBackupReader _reader;
    private readonly SiteBackupPruner _pruner;
    private readonly SiteBackupCipher _cipher;
    private readonly ISiteBackupStore _store;
    private readonly ISiteBackupSubjects _subjects;
    private readonly ISiteService _siteService;
    private readonly IDistributedLock _distributedLock;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteBackupService"/> class.
    /// </summary>
    /// <param name="queue">The queue.</param>
    /// <param name="records">The records.</param>
    /// <param name="restores">The records of restores.</param>
    /// <param name="reader">Finds the backups in the store.</param>
    /// <param name="pruner">Removes what is no longer kept.</param>
    /// <param name="cipher">Knows whether there is a key.</param>
    /// <param name="store">The store.</param>
    /// <param name="subjects">The sites.</param>
    /// <param name="siteService">The settings.</param>
    /// <param name="distributedLock">Keeps two requests for the same site apart.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    public SiteBackupService(
        ILeasedWorkQueue<SiteBackup> queue,
        SiteBackupRecords records,
        SiteRestoreRecords restores,
        SiteBackupReader reader,
        SiteBackupPruner pruner,
        SiteBackupCipher cipher,
        ISiteBackupStore store,
        ISiteBackupSubjects subjects,
        ISiteService siteService,
        IDistributedLock distributedLock,
        IClock clock,
        ILogger<SiteBackupService> logger)
    {
        _queue = queue;
        _records = records;
        _restores = restores;
        _reader = reader;
        _pruner = pruner;
        _cipher = cipher;
        _store = store;
        _subjects = subjects;
        _siteService = siteService;
        _distributedLock = distributedLock;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<string> CheckAsync(CancellationToken cancellationToken = default)
        => _cipher.Error ?? await _store.CheckAsync(await _records.AnyCompleteAsync(cancellationToken), cancellationToken);

    /// <inheritdoc/>
    public async Task<SiteBackup> RequestAsync(string siteId, SiteBackupReason reason, string requestedBy = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(siteId);

        if (await _subjects.FindAsync(siteId, cancellationToken) is not { } subject)
        {
            return null;
        }

        return await EnqueueAsync(subject, reason, requestedBy, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<int> RequestDueAsync(CancellationToken cancellationToken = default)
    {
        var settings = await _siteService.GetSettingsAsync<SiteBackupSettings>();
        var subjects = await _subjects.ListAsync(cancellationToken);
        var entries = await _records.ListIndexAsync(cancellationToken: cancellationToken);
        var requested = 0;

        foreach (var subject in subjects)
        {
            if (SiteBackupPlan.For(settings, subject).Every is { } every && IsDue([.. entries[subject.SiteId]], every))
            {
                await EnqueueAsync(subject, SiteBackupReason.Scheduled, requestedBy: null, cancellationToken);
                requested++;
            }
        }

        await PruneGoneAsync(settings, entries, subjects.Select(subject => subject.SiteId).ToHashSet(StringComparer.Ordinal), cancellationToken);

        return requested;
    }

    /// <inheritdoc/>
    public Task<SiteBackup> FindAsync(string backupId, CancellationToken cancellationToken = default)
        => _records.FindAsync(backupId, cancellationToken);

    /// <inheritdoc/>
    public Task<(IReadOnlyList<SiteBackup> Backups, int TotalCount)> PageAsync(string siteId, int page, int pageSize, CancellationToken cancellationToken = default)
        => _records.PageAsync(siteId, page, pageSize, cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<string, SiteBackupState>> GetStatesAsync(IReadOnlyCollection<string> siteIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(siteIds);

        var chosen = (await _records.ListIndexAsync(siteIds, cancellationToken))
            .ToDictionary(entries => entries.Key, entries => Choose([.. entries]), StringComparer.Ordinal);
        var backups = (await _records.GetAsync([.. chosen.Values.SelectMany(ids => new[] { ids.Newest, ids.Open, ids.Failed }).Where(id => id is not null)], cancellationToken))
            .ToDictionary(backup => backup.ItemId, StringComparer.Ordinal);

        return chosen.ToDictionary(
            pair => pair.Key,
            pair => new SiteBackupState
            {
                Newest = Get(pair.Value.Newest),
                Open = Get(pair.Value.Open),
                Failed = Get(pair.Value.Failed),
            },
            StringComparer.Ordinal);

        SiteBackup Get(string id)
            => id is null ? null : backups.GetValueOrDefault(id);
    }

    /// <inheritdoc/>
    public async Task<bool> RemoveAsync(string backupId, CancellationToken cancellationToken = default)
    {
        if (await _records.FindAsync(backupId, cancellationToken) is not { IsOpen: false } backup)
        {
            return false;
        }

        var (locker, locked) = await LockAsync(backup.SiteId, _removalLockExpiration);

        if (!locked)
        {
            return false;
        }

        await using var acquiredLock = locker;

        // A restore reads the backup, and maybe others of the site.
        if (await _restores.FindOpenAsync(backup.SiteId, cancellationToken) is not null)
        {
            return false;
        }

        if (backup.IsComplete)
        {
            foreach (var stored in (await _reader.ListAsync(backup.SiteId, cancellationToken)).Where(stored => stored.BackupId == backupId))
            {
                await _store.DeleteAsync(stored.Path, cancellationToken);
            }
        }

        await _records.DeleteAsync([backupId], cancellationToken);

        // Content that a backup being taken now relies on must not go. The next backup that removes one frees it then.
        if (await _records.FindOpenAsync(backup.SiteId, cancellationToken) is null)
        {
            await _pruner.SweepAsync(backup.SiteId, cancellationToken);
        }

        return true;
    }

    private async Task<SiteBackup> EnqueueAsync(SiteBackupSubject subject, SiteBackupReason reason, string requestedBy, CancellationToken cancellationToken)
    {
        var (locker, locked) = await LockAsync(subject.SiteId, _lockExpiration);

        if (!locked)
        {
            return await _records.FindOpenAsync(subject.SiteId, cancellationToken);
        }

        await using var acquiredLock = locker;

        if (await _records.FindOpenAsync(subject.SiteId, cancellationToken) is { } open)
        {
            return open;
        }

        var backup = new SiteBackup
        {
            SiteId = subject.SiteId,
            SiteName = subject.Name,
            Reason = reason,
            RequestedBy = requestedBy,
            CreatedUtc = _clock.UtcNow,
        };
        await _queue.EnqueueAsync(backup, cancellationToken);

        // Saved before the lock is free, so the next one finds it.
        await _records.SaveChangesAsync(cancellationToken);

        return backup;
    }

    private bool IsDue(List<SiteBackupIndex> entries, TimeSpan every)
    {
        var now = _clock.UtcNow;

        if (entries.Exists(entry => entry.Status is LeasedWorkItemStatus.Pending or LeasedWorkItemStatus.Claimed))
        {
            return false;
        }

        // The time it was asked for counts, or the time of the day would move on by as long as each backup takes.
        if (entries.Exists(entry => entry.Status == LeasedWorkItemStatus.Completed && entry.CreatedUtc > now - every + _early))
        {
            return false;
        }

        var retryAfter = every < _retryAfter ? every : _retryAfter;

        return !entries.Exists(entry => entry.Status == LeasedWorkItemStatus.DeadLettered && (entry.EndedUtc ?? entry.CreatedUtc) > now - retryAfter);
    }

    // The backups of a site that was removed are kept as long as they would have been, and then all of them go.
    private async Task PruneGoneAsync(SiteBackupSettings settings, ILookup<string, SiteBackupIndex> entries, HashSet<string> present, CancellationToken cancellationToken)
    {
        var retention = SiteBackupPlan.For(settings, subject: null).Retention;

        foreach (var gone in entries.Where(entries => !present.Contains(entries.Key)))
        {
            var expired = retention.ChooseExpired(
                gone.Where(entry => entry.TakenUtc is not null).Select(entry => new SiteBackupLocation(entry.ItemId, entry.TakenUtc.Value, Path: null)),
                _clock.UtcNow,
                keepNewest: false);

            if (expired.Count == 0)
            {
                continue;
            }

            try
            {
                await _pruner.PruneAsync(gone.Key, retention, isSiteThere: false, sweep: false, cancellationToken);
            }
            catch (SiteBackupException exception)
            {
                _logger.LogWarning(exception, "The expired backups of the site '{SiteId}', which was removed, couldn't be deleted.", gone.Key);
            }
        }
    }

    private static (string Newest, string Open, string Failed) Choose(List<SiteBackupIndex> entries)
    {
        var newest = entries.Where(entry => entry.Status == LeasedWorkItemStatus.Completed && entry.TakenUtc is not null).MaxBy(entry => entry.TakenUtc);
        var open = entries.Find(entry => entry.Status is LeasedWorkItemStatus.Pending or LeasedWorkItemStatus.Claimed);
        var failed = entries
            .Where(entry => entry.Status == LeasedWorkItemStatus.DeadLettered && (newest is null || entry.CreatedUtc > newest.CreatedUtc))
            .MaxBy(entry => entry.CreatedUtc);

        return (newest?.ItemId, open?.ItemId, failed?.ItemId);
    }

    internal static string GetLockName(string siteId)
        => $"SiteBackups_{siteId}";

    private Task<(ILocker Locker, bool Locked)> LockAsync(string siteId, TimeSpan expiration)
        => _distributedLock.TryAcquireLockAsync(GetLockName(siteId), _lockTimeout, expiration);
}
