using CrestApps.OrchardCore.SiteBackups.Core.Telemetry;
using CrestApps.OrchardCore.SiteBackups.Models;
using CrestApps.OrchardCore.SiteBackups.Services;
using CrestApps.OrchardCore.WorkQueues;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.SiteBackups.Core.Services;

/// <summary>
/// Does a restore that was asked for: it makes a second database and folder, fills and compares them while the site goes
/// on, and then moves the site to them. What fails before that leaves the site as it was.
/// </summary>
public sealed class SiteRestoreHandler : ILeasedWorkHandler<SiteRestore>
{
    /// <summary>
    /// How often a restore is tried before it has failed.
    /// </summary>
    public const int MaxAttempts = 3;

    private readonly ILeasedWorkQueue<SiteRestore> _queue;
    private readonly SiteBackupRecords _backups;
    private readonly ISiteBackupSubjects _subjects;
    private readonly ISiteRestoreTarget _target;
    private readonly SiteRestorer _restorer;
    private readonly SiteBackupWorkFolders _workFolders;
    private readonly IEnumerable<ISiteBackupAlertSender> _alerts;
    private readonly IHostApplicationLifetime _lifetime;
    private readonly IClock _clock;
    private readonly SiteBackupsOptions _options;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteRestoreHandler"/> class.
    /// </summary>
    /// <param name="queue">The queue.</param>
    /// <param name="backups">The records of backups.</param>
    /// <param name="subjects">The sites.</param>
    /// <param name="target">Makes the places and moves the site.</param>
    /// <param name="restorer">Fills a place.</param>
    /// <param name="workFolders">Makes the folder the backup is decrypted in.</param>
    /// <param name="alerts">Tell people about a trial that failed.</param>
    /// <param name="lifetime">Says when the application stops.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="options">The host's configuration.</param>
    /// <param name="logger">The logger.</param>
    public SiteRestoreHandler(
        ILeasedWorkQueue<SiteRestore> queue,
        SiteBackupRecords backups,
        ISiteBackupSubjects subjects,
        ISiteRestoreTarget target,
        SiteRestorer restorer,
        SiteBackupWorkFolders workFolders,
        IEnumerable<ISiteBackupAlertSender> alerts,
        IHostApplicationLifetime lifetime,
        IClock clock,
        IOptions<SiteBackupsOptions> options,
        ILogger<SiteRestoreHandler> logger)
    {
        _queue = queue;
        _backups = backups;
        _subjects = subjects;
        _target = target;
        _restorer = restorer;
        _workFolders = workFolders;
        _alerts = alerts;
        _lifetime = lifetime;
        _clock = clock;
        _options = options.Value;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<LeasedWorkOutcome> HandleAsync(SiteRestore work, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(work);

        // A backup that began first is let through, as it reads what the switch moves away.
        if (await _backups.FindOpenAsync(work.SiteId, cancellationToken) is { Status: LeasedWorkItemStatus.Claimed })
        {
            return LeasedWorkOutcome.Wait("A backup of the site is being taken.");
        }

        using var telemetry = SiteBackupsTelemetry.StartRestore(work.Kind);

        try
        {
            if (!await RunAsync(work, cancellationToken))
            {
                // Another server has it now, and settles it.
                telemetry.SetOutcome("lost");

                return LeasedWorkOutcome.Done;
            }

            telemetry.Succeed();

            return LeasedWorkOutcome.Done;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            telemetry.Fail(exception);

            var failure = exception as SiteBackupException ?? new SiteBackupException(SiteBackupErrors.Unexpected, exception.GetType().Name, exception);
            telemetry.AddMetricTag(SiteBackupsTelemetry.ReasonTag, failure.Error);

            var isFinal = failure.NeedsPerson || failure.Error is not (SiteBackupErrors.DatabaseUnavailable or SiteBackupErrors.FolderUnavailable or SiteBackupErrors.Unexpected);

            if (!await RecordFailureAsync(work, failure, isFinal || work.AttemptCount + 1 >= MaxAttempts))
            {
                // The places are those of the server that has it now.
                telemetry.SetOutcome("lost");

                return LeasedWorkOutcome.Done;
            }

            await CleanUpAsync(work);

            if (isFinal)
            {
                return LeasedWorkOutcome.GiveUp(failure.Message);
            }

            // The message of an exception of a database can hold what a person wrote, so the queue keeps only ours.
            throw failure;
        }
    }

    private async Task<bool> RunAsync(SiteRestore work, CancellationToken cancellationToken)
    {
        using var timeLimit = new CancellationTokenSource(_options.TimeLimit);
        await using var renewal = new LeasedWorkRenewal<SiteRestore>(_queue, _clock, _logger, work, _options.Lease);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, renewal.Lost, timeLimit.Token, _lifetime.ApplicationStopping);

        try
        {
            if (work.Kind != SiteRestoreKind.Previous && work.Stage != SiteRestoreStage.Switching)
            {
                await FillAsync(work, stop.Token);
            }

            string error = null;

            if (work.Kind == SiteRestoreKind.Drill)
            {
                await _target.RemoveUnusedPlacesAsync(work.SiteId, CancellationToken.None);
            }
            else
            {
                await SetAsync(work, restore => restore.Stage = SiteRestoreStage.Switching);
                error = await _target.SwitchAsync(work.SiteId, work.PlaceId, work.Kind == SiteRestoreKind.Previous ? null : work.RestorePointUtc, stop.Token);
            }

            await SetAsync(work, restore =>
            {
                restore.Stage = SiteRestoreStage.Done;
                restore.EndedUtc = _clock.UtcNow;
                restore.Error = error;
            });

            return true;
        }
        catch (OperationCanceledException) when (renewal.Lost.IsCancellationRequested)
        {
            return false;
        }
        catch (OperationCanceledException exception) when (timeLimit.IsCancellationRequested)
        {
            throw new SiteBackupException(SiteBackupErrors.TimedOut, $"It took longer than {_options.TimeLimit}.", exception);
        }
    }

    private async Task FillAsync(SiteRestore work, CancellationToken cancellationToken)
    {
        // What a process that was killed left.
        await _target.RemoveUnusedPlacesAsync(work.SiteId, cancellationToken);
        await SetAsync(work, restore => restore.Stage = SiteRestoreStage.Database);

        using var folder = _workFolders.Create(work.ItemId);
        var content = work.Kind == SiteRestoreKind.Moment
            ? await _restorer.OpenMomentAsync(await _subjects.GetSourceAsync(work.SiteId, cancellationToken), work.RestorePointUtc.Value, folder.Path, cancellationToken)
            : await _restorer.OpenBackupAsync(work.SiteId, work.BackupId, folder.Path, cancellationToken);
        var place = await _target.CreatePlaceAsync(work.SiteId, cancellationToken);

        await _restorer.RestoreAsync(content, place, stage => SetAsync(work, restore => restore.Stage = stage), cancellationToken);
        await SetAsync(work, restore =>
        {
            restore.PlaceId = place.PlaceId;
            restore.RestorePointUtc = content.RestorePointUtc;
        });
    }

    // Writes to the record when this server still has it, and to the copy it works with.
    private async Task SetAsync(SiteRestore work, Action<SiteRestore> change)
    {
        var saved = await _queue.UpdateAsync(work.ItemId, stored =>
        {
            if (!LeasedWorkRenewal<SiteRestore>.IsHeld(stored, work))
            {
                return false;
            }

            change(stored);

            return true;
        }, CancellationToken.None);

        if (saved is null)
        {
            throw new InvalidOperationException("Another server does the restore now.");
        }

        change(work);
    }

    private async Task CleanUpAsync(SiteRestore work)
    {
        try
        {
            await _target.RemoveUnusedPlacesAsync(work.SiteId, CancellationToken.None);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "What the restore '{RestoreId}' left couldn't be removed. The next restore of the site tries it again.", work.ItemId);
        }
    }

    private async Task<bool> RecordFailureAsync(SiteRestore work, SiteBackupException failure, bool isLast)
    {
        var saved = await _queue.UpdateAsync(work.ItemId, stored =>
        {
            if (!LeasedWorkRenewal<SiteRestore>.IsHeld(stored, work))
            {
                return false;
            }

            stored.Error = failure.Error;
            stored.EndedUtc = isLast ? _clock.UtcNow : null;
            stored.Stage = SiteRestoreStage.Waiting;

            return true;
        }, CancellationToken.None);

        if (!isLast || saved is not { Kind: SiteRestoreKind.Drill })
        {
            return saved is not null;
        }

        foreach (var alert in _alerts)
        {
            try
            {
                await alert.SendDrillFailedAsync(saved, CancellationToken.None);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Nobody could be told that the trial '{RestoreId}' failed.", work.ItemId);
            }
        }

        return true;
    }
}
