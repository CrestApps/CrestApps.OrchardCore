using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Surveys.Core.Runtime;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Surveys.Services;

/// <summary>
/// Removes, every hour, the files of survey responses that no answer kept a day after they were stored, such as the
/// files of a deleted response or of a request that failed after storing them (<see cref="SurveyResponseOrphanFileSweeper"/>).
/// </summary>
public sealed class SurveyResponseOrphanFilesJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "SurveyResponseOrphanFiles";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(10);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<SurveyResponseOrphanFilesJob>("Remove survey files no answer kept");
        job.Description = LocalizationSource.Create<SurveyResponseOrphanFilesJob>("Removes the files of survey responses that no answer kept a day after they were stored.");
        job.Schedule = "47 * * * *";
    }

    /// <inheritdoc/>
    protected override Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
        => serviceProvider.GetRequiredService<SurveyResponseOrphanFileSweeper>().SweepAsync(cancellationToken);
}
