using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Workforce.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Workforce.Jobs;

/// <summary>
/// Reminds workers of their shifts as long before they start as each chose.
/// </summary>
public sealed class ShiftReminderJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "ShiftReminder";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(5);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<ShiftReminderJob>("Shift reminders");
        job.Description = LocalizationSource.Create<ShiftReminderJob>("Reminds each worker of a shift as long before it starts as they chose in My Work, once per shift.");
        job.Schedule = "*/5 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        run.AddItems(await serviceProvider.GetRequiredService<ShiftReminderService>().SendDueAsync(cancellationToken), "sent");
    }
}
