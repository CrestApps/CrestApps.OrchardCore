using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Scheduling.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Scheduling.Jobs;

/// <summary>
/// Ends appointment holds that ran out, every minute.
/// </summary>
public sealed class AppointmentHoldsJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "AppointmentHolds";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(2);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<AppointmentHoldsJob>("Appointment holds");
        job.Description = LocalizationSource.Create<AppointmentHoldsJob>("Ends appointment holds that ran out, so their time can be booked again.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        run.AddItems(await serviceProvider.GetRequiredService<IAppointmentService>().ExpireHoldsAsync(cancellationToken), "expired");
        run.AddItems(await serviceProvider.GetRequiredService<ISchedulingSessionService>().ExpireOffersAsync(cancellationToken), "offers passed on");
    }
}
