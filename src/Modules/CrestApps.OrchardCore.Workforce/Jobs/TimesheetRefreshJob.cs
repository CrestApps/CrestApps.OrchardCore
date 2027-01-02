using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Workforce.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Workforce.Jobs;

/// <summary>
/// Works out again the timesheets of the workers who punched or had a shift lately, so missed punches and no-shows
/// are raised without anyone opening their timesheet.
/// </summary>
public sealed class TimesheetRefreshJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "TimesheetRefresh";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromHours(1);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<TimesheetRefreshJob>("Timesheet refresh");
        job.Description = LocalizationSource.Create<TimesheetRefreshJob>("Works out the timesheets of workers who punched or had a shift in the last day and a half, raising missed punches and no-shows.");
        job.Schedule = "40 * * * *";
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        run.AddItems(await serviceProvider.GetRequiredService<TimesheetRefresher>().RefreshAsync(cancellationToken), "refreshed");
    }
}
