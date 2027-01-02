using CrestApps.OrchardCore.SiteBackups.Core.Telemetry;
using CrestApps.OrchardCore.SiteBackups.Models;
using CrestApps.OrchardCore.SiteBackups.Services;
using CrestApps.OrchardCore.WorkQueues;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.SiteBackups.Core.Services;

/// <summary>
/// Takes a backup that was asked for, and then removes the ones that are no longer kept.
/// </summary>
public sealed class SiteBackupHandler : ILeasedWorkHandler<SiteBackup>
{
    /// <summary>
    /// How often a backup is tried before it has failed.
    /// </summary>
    public const int MaxAttempts = 3;

    // A backup that fails is tried again all day, and people are told once.
    private static readonly TimeSpan _alertPause = TimeSpan.FromHours(20);

    private readonly ILeasedWorkQueue<SiteBackup> _queue;
    private readonly ISiteBackupSubjects _subjects;
    private readonly ISiteBackupService _service;
    private readonly SiteRestoreRecords _restores;
    private readonly SiteBackupWriter _writer;
    private readonly SiteBackupPruner _pruner;
    private readonly IEnumerable<ISiteBackupAlertSender> _alerts;
    private readonly ISiteService _siteService;
    private readonly IHostApplicationLifetime _lifetime;
    private readonly IClock _clock;
    private readonly SiteBackupsOptions _options;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteBackupHandler"/> class.
    /// </summary>
    /// <param name="queue">The queue.</param>
    /// <param name="subjects">The sites.</param>
    /// <param name="service">Looks whether backups can be taken.</param>
    /// <param name="restores">The records of restores.</param>
    /// <param name="writer">Writes the backup.</param>
    /// <param name="pruner">Removes the older ones.</param>
    /// <param name="alerts">Tell people about a backup that failed.</param>
    /// <param name="siteService">The settings.</param>
    /// <param name="lifetime">Says when the application stops.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="options">The host's configuration.</param>
    /// <param name="logger">The logger.</param>
    public SiteBackupHandler(
        ILeasedWorkQueue<SiteBackup> queue,
        ISiteBackupSubjects subjects,
        ISiteBackupService service,
        SiteRestoreRecords restores,
        SiteBackupWriter writer,
        SiteBackupPruner pruner,
        IEnumerable<ISiteBackupAlertSender> alerts,
        ISiteService siteService,
        IHostApplicationLifetime lifetime,
        IClock clock,
        IOptions<SiteBackupsOptions> options,
        ILogger<SiteBackupHandler> logger)
    {
        _queue = queue;
        _subjects = subjects;
        _service = service;
        _restores = restores;
        _writer = writer;
        _pruner = pruner;
        _alerts = alerts;
        _siteService = siteService;
        _lifetime = lifetime;
        _clock = clock;
        _options = options.Value;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<LeasedWorkOutcome> HandleAsync(SiteBackup work, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(work);

        // A restore moves what a backup reads, and reads backups that would be removed after this one.
        if (await _restores.FindOpenAsync(work.SiteId, cancellationToken) is not null)
        {
            return LeasedWorkOutcome.Wait("The site is being restored.");
        }

        using var telemetry = SiteBackupsTelemetry.StartBackup();

        // One that failed before this one left content behind, which is found once this one is complete.
        var failedBefore = (await _service.GetStatesAsync([work.SiteId], cancellationToken)).GetValueOrDefault(work.SiteId)?.Failed;

        try
        {
            var result = await TakeAsync(work, cancellationToken);

            if (result is null)
            {
                // Another server has it now, and settles it.
                telemetry.SetOutcome("lost");

                return LeasedWorkOutcome.Done;
            }

            telemetry.Succeed();
            SiteBackupsTelemetry.RecordStored(result.StoredSize);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            telemetry.Fail(exception);

            var failure = exception as SiteBackupException ?? new SiteBackupException(SiteBackupErrors.Unexpected, exception.GetType().Name, exception);
            telemetry.AddMetricTag(SiteBackupsTelemetry.ReasonTag, failure.Error);

            await RecordFailureAsync(work, failure, isKnown: failedBefore?.EndedUtc > _clock.UtcNow - _alertPause);

            if (failure.NeedsPerson)
            {
                return LeasedWorkOutcome.GiveUp(failure.Message);
            }

            // The message of an exception of a database can hold what a person wrote, so the queue keeps only ours.
            throw failure;
        }

        await PruneAsync(work, sweep: failedBefore is not null || work.FenceToken > 1, cancellationToken);

        return LeasedWorkOutcome.Done;
    }

    private async Task<SiteBackupResult> TakeAsync(SiteBackup work, CancellationToken cancellationToken)
    {
        if (await _service.CheckAsync(cancellationToken) is { } error)
        {
            throw new SiteBackupException(error);
        }

        var source = await _subjects.GetSourceAsync(work.SiteId, cancellationToken)
            ?? throw new SiteBackupException(SiteBackupErrors.SiteNotFound);

        using var timeLimit = new CancellationTokenSource(_options.TimeLimit);
        SiteBackupResult result;

        await using (var renewal = new LeasedWorkRenewal<SiteBackup>(_queue, _clock, _logger, work, _options.Lease))
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, renewal.Lost, timeLimit.Token, _lifetime.ApplicationStopping);

            try
            {
                result = await _writer.WriteAsync(source, work.ItemId, stop.Token);
            }
            catch (OperationCanceledException) when (renewal.Lost.IsCancellationRequested)
            {
                return null;
            }
            catch (OperationCanceledException exception) when (timeLimit.IsCancellationRequested)
            {
                throw new SiteBackupException(SiteBackupErrors.TimedOut, $"It took longer than {_options.TimeLimit}.", exception);
            }
        }

        var saved = await _queue.UpdateAsync(work.ItemId, stored =>
        {
            if (!LeasedWorkRenewal<SiteBackup>.IsHeld(stored, work))
            {
                return false;
            }

            SiteBackupPruner.Describe(stored, result.Manifest);
            stored.StoredSize = result.StoredSize;

            return true;
        }, CancellationToken.None);

        return saved is null ? null : result;
    }

    private async Task RecordFailureAsync(SiteBackup work, SiteBackupException failure, bool isKnown)
    {
        var isLast = failure.NeedsPerson || work.AttemptCount + 1 >= MaxAttempts;
        var saved = await _queue.UpdateAsync(work.ItemId, stored =>
        {
            if (!LeasedWorkRenewal<SiteBackup>.IsHeld(stored, work))
            {
                return false;
            }

            stored.Error = failure.Error;
            stored.EndedUtc = isLast ? _clock.UtcNow : null;

            return true;
        }, CancellationToken.None);

        if (!isLast || isKnown || saved is null)
        {
            return;
        }

        foreach (var alert in _alerts)
        {
            try
            {
                await alert.SendFailedAsync(saved, CancellationToken.None);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Nobody could be told that the backup '{BackupId}' failed.", work.ItemId);
            }
        }
    }

    // The backup is complete whatever happens here, and the next one cleans up again.
    private async Task PruneAsync(SiteBackup work, bool sweep, CancellationToken cancellationToken)
    {
        try
        {
            var subject = await _subjects.FindAsync(work.SiteId, cancellationToken);
            var plan = SiteBackupPlan.For(await _siteService.GetSettingsAsync<SiteBackupSettings>(), subject);

            await _pruner.PruneAsync(work.SiteId, plan.Retention, isSiteThere: subject is not null, sweep, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "The older backups of the site '{SiteId}' couldn't be removed.", work.SiteId);
        }
    }
}
