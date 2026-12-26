using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Workforce.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Workforce.Jobs;

/// <summary>
/// Brings the days of approved time off into Time Tracker as they start; entries aren't kept ahead of their time.
/// </summary>
public sealed class TimeOffTimeTrackerJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "TimeOffTimeTracker";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(30);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<TimeOffTimeTrackerJob>("Time off to Time Tracker");
        job.Description = LocalizationSource.Create<TimeOffTimeTrackerJob>("Keeps the days of approved time off that started yesterday or today in Time Tracker.");
        job.Schedule = "5 * * * *";
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var now = await serviceProvider.GetRequiredService<ILocalClock>().GetLocalNowAsync();

        run.AddItems(await serviceProvider.GetRequiredService<TimeOffTimeTrackerRefresher>().RunAsync(DateOnly.FromDateTime(now.DateTime), cancellationToken), "refreshed");
    }
}
