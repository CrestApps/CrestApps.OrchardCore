using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Workforce.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Workforce.Jobs;

/// <summary>
/// Brings the punches made before the time clock kept time in Time Tracker in, a batch of workers at a time, until
/// every worker with a login is done.
/// </summary>
public sealed class TimeClockTrackerBackfillJob : OneTimeJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "TimeClockTrackerBackfill";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(30);

    /// <inheritdoc/>
    protected override string JobName => Name;

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<TimeClockTrackerBackfillJob>("Time clock to Time Tracker");
        job.Description = LocalizationSource.Create<TimeClockTrackerBackfillJob>("Brings earlier punches into Time Tracker, 25 workers at a time, once.");
        job.Schedule = "*/5 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task<bool> ExecuteBatchAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var (synced, completed) = await serviceProvider.GetRequiredService<TimeClockTrackerBackfill>().RunAsync(25, cancellationToken);

        run.AddItems(synced, "synced");

        return completed;
    }
}
