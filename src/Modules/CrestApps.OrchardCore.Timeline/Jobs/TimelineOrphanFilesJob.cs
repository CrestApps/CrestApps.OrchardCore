using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Timeline.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Timeline.Jobs;

/// <summary>
/// Removes, every hour, the files that no timeline entry kept a day after they were stored, such as those of a request
/// that failed after storing them (<see cref="TimelineOrphanFileSweeper"/>).
/// </summary>
public sealed class TimelineOrphanFilesJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "TimelineOrphanFiles";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(10);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<TimelineOrphanFilesJob>("Remove files no timeline entry kept");
        job.Description = LocalizationSource.Create<TimelineOrphanFilesJob>("Removes the files of records with a timeline that no entry kept a day after they were stored.");
        job.Schedule = "17 * * * *";
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        run.AddItems(await serviceProvider.GetRequiredService<TimelineOrphanFileSweeper>().SweepAsync(cancellationToken), "removed");
    }
}
