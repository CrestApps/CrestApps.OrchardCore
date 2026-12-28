using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Indexes;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Telemetry;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using OrchardCore.Modules;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Jobs;

/// <summary>
/// Resumes activity loads that stopped recording progress, such as a load whose process was restarted part-way, and
/// gives up with a stated reason on a load that keeps stopping.
/// </summary>
/// <remarks>
/// A load runs in the background after the request that started it. When that process stopped, the load stopped
/// with it, and its batch stayed "Loading" for good: it could not be loaded again, removed, or told apart from a load
/// still running. Each page a load commits now records a heartbeat and the record it reached, so a load whose
/// heartbeat has gone quiet is dead, and is carried on from there.
/// </remarks>
public sealed class ActivityBatchLoadWatchdogJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "ActivityBatchLoadWatchdog";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(30);

    /// <summary>
    /// How long a load may go without committing progress before it is taken for dead. A page of a load commits well
    /// inside this, dialing included.
    /// </summary>
    internal static readonly TimeSpan StallThreshold = TimeSpan.FromMinutes(10);

    /// <summary>
    /// How many times a load is resumed before it is stopped with a reason, so a load that brings its process down
    /// every time is not restarted for ever.
    /// </summary>
    internal const int MaxResumes = 3;

    private static readonly OmnichannelActivityBatchStatus[] _runningStatuses =
    [
        OmnichannelActivityBatchStatus.Started,
        OmnichannelActivityBatchStatus.Loading,
    ];

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<ActivityBatchLoadWatchdogJob>("Omnichannel activity load watchdog");
        job.Description = LocalizationSource.Create<ActivityBatchLoadWatchdogJob>("Resumes activity loads that stopped part-way, for example because the server restarted.");

        // A load counts as stopped after ten minutes, so looking for one each minute finds nothing sooner that matters.
        // Not on the minute of the other five-minute jobs.
        job.Schedule = "3-59/5 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var session = serviceProvider.GetRequiredService<ISession>();
        var registry = serviceProvider.GetRequiredService<ActivityBatchLoadRegistry>();
        var clock = serviceProvider.GetRequiredService<IClock>();
        var logger = serviceProvider.GetRequiredService<ILogger<ActivityBatchLoadWatchdogJob>>();

        var batches = await session.Query<OmnichannelActivityBatch, OmnichannelActivityBatchIndex>(
                index => index.Status.IsIn(_runningStatuses),
                collection: OmnichannelConstants.CollectionName)
            .ListAsync(cancellationToken);

        var now = clock.UtcNow;

        var stalledLoads = batches
            .Where(batch => !registry.IsRunning(batch.ItemId) && IsStalled(batch, now))
            .ToList();

        // Recorded on every sweep from the loads it just read, so the gauge never queries the database itself.
        OmnichannelTelemetry.Record(OmnichannelTelemetry.BatchLoadsStalled, stalledLoads.Count);

        // One load is resumed a run; any other stalled load is picked up on a following run.
        var stalled = stalledLoads
            .OrderBy(batch => batch.LoadHeartbeatUtc ?? batch.LoadStartedUtc ?? DateTime.MinValue)
            .FirstOrDefault();

        if (stalled is null)
        {
            run.Skip();

            return;
        }

        if (stalledLoads.Count > 1)
        {
            run.BudgetExceeded();
        }

        // A load that was loading before loads recorded where they had got to cannot be carried on: started again from
        // the beginning, it would load every record it had already loaded a second time.
        if (stalled.Status == OmnichannelActivityBatchStatus.Loading && stalled.LoadCursor is null)
        {
            stalled.Status = OmnichannelActivityBatchStatus.New;
            stalled.LoadError = $"The load stopped part-way after loading {stalled.TotalLoaded ?? 0} activities, most likely because the server restarted, and it was started before loads could be resumed. Load it again with Prevent duplicates turned on, so the records already loaded are not loaded twice.";

            await session.SaveAsync(stalled, collection: OmnichannelConstants.CollectionName, cancellationToken: cancellationToken);
            await session.SaveChangesAsync(cancellationToken);

            logger.LogWarning(
                "The activity load '{BatchId}' was left loading with no record of where it had got to; it was stopped so it can be loaded again.",
                stalled.ItemId);

            RecordAction(run, OmnichannelTelemetry.WatchdogReset);

            return;
        }

        if (stalled.LoadResumeCount >= MaxResumes)
        {
            stalled.Status = OmnichannelActivityBatchStatus.New;
            stalled.LoadError = $"The load stopped part-way {stalled.LoadResumeCount + 1} times and was not resumed again, after loading {stalled.TotalLoaded ?? 0} activities. Check the log for what stopped it, then load it again; turn on Prevent duplicates so the records already loaded are not loaded twice.";

            await session.SaveAsync(stalled, collection: OmnichannelConstants.CollectionName, cancellationToken: cancellationToken);
            await session.SaveChangesAsync(cancellationToken);

            logger.LogWarning(
                "The activity load '{BatchId}' stopped part-way {Count} times and was given up.",
                stalled.ItemId,
                stalled.LoadResumeCount + 1);

            RecordAction(run, OmnichannelTelemetry.WatchdogGaveUp);

            return;
        }

        stalled.LoadResumeCount++;
        stalled.LoadHeartbeatUtc = now;

        // Committed before the load runs again, so the count holds even if the resumed run brings the process down.
        await session.SaveAsync(stalled, collection: OmnichannelConstants.CollectionName, cancellationToken: cancellationToken);
        await session.SaveChangesAsync(cancellationToken);

        logger.LogWarning(
            "The activity load '{BatchId}' stopped recording progress while {Status}; resuming it (resume {Count} of {Max}).",
            stalled.ItemId,
            stalled.Status,
            stalled.LoadResumeCount,
            MaxResumes);

        RecordAction(run, OmnichannelTelemetry.WatchdogResumed);

        await serviceProvider.GetRequiredService<IActivityBatchLoadCoordinator>().ResumeAsync(stalled.ItemId, cancellationToken);
    }

    private static void RecordAction(MeasuredTaskRun run, string action)
    {
        run.AddItems(1, action);
    }

    /// <summary>
    /// Gets whether a load has gone quiet for longer than a live load ever does. A load started before loads recorded
    /// their progress has no heartbeat at all, and its process has been restarted since, so it is taken for dead.
    /// </summary>
    /// <param name="batch">The batch being loaded.</param>
    /// <param name="utcNow">The current time.</param>
    internal static bool IsStalled(OmnichannelActivityBatch batch, DateTime utcNow)
    {
        var lastProgress = batch.LoadHeartbeatUtc ?? batch.LoadStartedUtc;

        return lastProgress is null || utcNow - lastProgress.Value > StallThreshold;
    }
}
