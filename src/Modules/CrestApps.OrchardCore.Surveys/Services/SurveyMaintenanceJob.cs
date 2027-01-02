using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Surveys.Core.Runtime;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Surveys.Services;

/// <summary>
/// Hourly upkeep of responses: abandons idle responses, applies retention, deletes old participation records and
/// submits responses whose deadline was missed.
/// </summary>
public sealed class SurveyMaintenanceJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "SurveyMaintenance";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(15);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<SurveyMaintenanceJob>("Survey upkeep");
        job.Description = LocalizationSource.Create<SurveyMaintenanceJob>("Abandons idle survey responses, applies retention and removes old participation records.");
        job.Schedule = "17 * * * *";
    }

    /// <inheritdoc/>
    protected override Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
        => serviceProvider.GetRequiredService<SurveyMaintenanceService>().RunAsync(cancellationToken: cancellationToken);
}
