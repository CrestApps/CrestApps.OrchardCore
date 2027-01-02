using CrestApps.OrchardCore.Calendars.Core.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Calendars.Jobs;

/// <summary>
/// Raises the due "starting soon" and "completed" reminders every minute, and forgets reminders older than a week.
/// </summary>
public sealed class CalendarReminderJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "CalendarReminder";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(2);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<CalendarReminderJob>("Calendar reminders");
        job.Description = LocalizationSource.Create<CalendarReminderJob>("Raises the 'starting soon' and 'completed' moments of calendar events.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        // Old reminder records are removed by the platform retention job (CalendarReminderLogRetentionPolicy).
        run.AddItems(await serviceProvider.GetRequiredService<CalendarReminderService>().RunAsync(cancellationToken), "raised");
    }
}
