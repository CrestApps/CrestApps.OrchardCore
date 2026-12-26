using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Workforce.Jobs;

/// <summary>
/// Accrues every worker's time-off policies for the periods that have ended. A run writes each period once, so it is
/// safe to run often.
/// </summary>
public sealed class TimeOffAccrualJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "TimeOffAccrual";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromHours(1);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<TimeOffAccrualJob>("Time off accrual");
        job.Description = LocalizationSource.Create<TimeOffAccrualJob>("Adds what time-off policies accrue to workers' balances for the periods that have ended, and expires what is above the carryover limit at each reset date.");
        job.Schedule = "15 * * * *";
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var now = await serviceProvider.GetRequiredService<ILocalClock>().GetLocalNowAsync();
        var accrued = await serviceProvider.GetRequiredService<ITimeOffAccrualService>().RunAsync(DateOnly.FromDateTime(now.DateTime), cancellationToken);

        run.AddItems(accrued.Workers, "workers");
        run.AddItems(accrued.Entries, "entries");
    }
}
