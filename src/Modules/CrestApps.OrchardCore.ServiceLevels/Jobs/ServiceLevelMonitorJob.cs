using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.ServiceLevels.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.ServiceLevels.Jobs;

/// <summary>
/// Raises service level warnings and breaches every minute.
/// </summary>
public sealed class ServiceLevelMonitorJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "ServiceLevelMonitor";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(5);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<ServiceLevelMonitorJob>("Service levels");
        job.Description = LocalizationSource.Create<ServiceLevelMonitorJob>("Raises a warning when a record is close to missing a service level target, and a breach when it misses it, once each.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        run.AddItems(await serviceProvider.GetRequiredService<ServiceLevelMonitor>().CheckAsync(cancellationToken), "raised");
    }
}
