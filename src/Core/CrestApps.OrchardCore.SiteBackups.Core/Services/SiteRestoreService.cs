using System.Security.Cryptography;
using CrestApps.OrchardCore.SiteBackups.Models;
using CrestApps.OrchardCore.SiteBackups.Services;
using CrestApps.OrchardCore.WorkQueues;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.SiteBackups.Core.Services;

/// <summary>
/// The default <see cref="ISiteRestoreService"/>.
/// </summary>
public sealed class SiteRestoreService : ISiteRestoreService
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan _drillEvery = TimeSpan.FromDays(7);

    private readonly ILeasedWorkQueue<SiteRestore> _queue;
    private readonly SiteRestoreRecords _records;
    private readonly SiteBackupRecords _backups;
    private readonly SiteRestorer _restorer;
    private readonly ISiteBackupService _service;
    private readonly ISiteBackupSubjects _subjects;
    private readonly ISiteService _siteService;
    private readonly IDistributedLock _distributedLock;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteRestoreService"/> class.
    /// </summary>
    /// <param name="queue">The queue.</param>
    /// <param name="records">The records of restores.</param>
    /// <param name="backups">The records of backups.</param>
    /// <param name="restorer">Knows the moments a site can be restored to.</param>
    /// <param name="service">Looks whether backups can be read.</param>
    /// <param name="subjects">The sites.</param>
    /// <param name="siteService">The settings.</param>
    /// <param name="distributedLock">Keeps two requests for the same site apart.</param>
    /// <param name="clock">The clock.</param>
    public SiteRestoreService(
        ILeasedWorkQueue<SiteRestore> queue,
        SiteRestoreRecords records,
        SiteBackupRecords backups,
        SiteRestorer restorer,
        ISiteBackupService service,
        ISiteBackupSubjects subjects,
        ISiteService siteService,
        IDistributedLock distributedLock,
        IClock clock)
    {
        _queue = queue;
        _records = records;
        _backups = backups;
        _restorer = restorer;
        _service = service;
        _subjects = subjects;
        _siteService = siteService;
        _distributedLock = distributedLock;
        _clock = clock;
    }

    /// <inheritdoc/>
    public async Task<SiteRestore> RequestAsync(SiteRestoreRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (await _subjects.FindAsync(request.SiteId, cancellationToken) is not { } subject)
        {
            return null;
        }

        var restorePointUtc = request.MomentUtc;

        if (request.Kind is SiteRestoreKind.Backup or SiteRestoreKind.Drill)
        {
            if (await _backups.FindAsync(request.BackupId, cancellationToken) is not { IsComplete: true } backup || backup.SiteId != request.SiteId)
            {
                return null;
            }

            restorePointUtc = backup.TakenUtc;
        }

        // The lock a backup is removed under, so the one that is restored stays.
        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(SiteBackupService.GetLockName(request.SiteId), _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return null;
        }

        await using var acquiredLock = locker;

        if (await _records.FindOpenAsync(request.SiteId, cancellationToken) is not null)
        {
            return null;
        }

        var restore = new SiteRestore
        {
            SiteId = subject.SiteId,
            SiteName = subject.Name,
            Kind = request.Kind,
            BackupId = request.BackupId,
            PlaceId = request.PlaceId,
            RestorePointUtc = restorePointUtc,
            RequestedBy = request.RequestedBy,
            CreatedUtc = _clock.UtcNow,
        };
        await _queue.EnqueueAsync(restore, cancellationToken);
        await _records.SaveChangesAsync(cancellationToken);

        return restore;
    }

    /// <inheritdoc/>
    public async Task<SiteRestore> RequestDueDrillAsync(CancellationToken cancellationToken = default)
    {
        if (!(await _siteService.GetSettingsAsync<SiteBackupSettings>()).TryWeekly ||
            await _records.FindNewestDrillAsync(ended: false, cancellationToken) is { } last && last.CreatedUtc > _clock.UtcNow - _drillEvery)
        {
            return null;
        }

        var states = await _service.GetStatesAsync([.. (await _subjects.ListAsync(cancellationToken)).Select(subject => subject.SiteId)], cancellationToken);
        var backups = states.Values.Select(state => state.Newest).Where(backup => backup is not null).ToList();

        if (backups.Count == 0)
        {
            return null;
        }

        var backup = backups[RandomNumberGenerator.GetInt32(backups.Count)];

        return await RequestAsync(new SiteRestoreRequest { SiteId = backup.SiteId, Kind = SiteRestoreKind.Drill, BackupId = backup.ItemId }, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<SiteMomentRange> GetMomentsAsync(string siteId, CancellationToken cancellationToken = default)
        => _restorer.GetMoments(await _subjects.GetSourceAsync(siteId, cancellationToken));

    /// <inheritdoc/>
    public async Task<SiteRestoreState> GetStateAsync(string siteId, CancellationToken cancellationToken = default)
        => new()
        {
            Open = await _records.FindOpenAsync(siteId, cancellationToken),
            Newest = await _records.FindNewestAsync(siteId, cancellationToken),
        };

    /// <inheritdoc/>
    public Task<SiteRestore> FindNewestDrillAsync(CancellationToken cancellationToken = default)
        => _records.FindNewestDrillAsync(ended: true, cancellationToken);
}
