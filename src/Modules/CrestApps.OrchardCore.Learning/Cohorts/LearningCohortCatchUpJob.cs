using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Learning.Cohorts;

/// <summary>
/// Every hour: enrolls the members of linked cohorts that a missed membership change left out, and ends what a cohort
/// gave people who are no longer in it (<see cref="CohortLearningSync.CatchUpAsync"/>).
/// </summary>
public sealed class LearningCohortCatchUpJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "LearningCohortCatchUp";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(15);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<LearningCohortCatchUpJob>("Learning cohort catch-up");
        job.Description = LocalizationSource.Create<LearningCohortCatchUpJob>("Enrolls members of linked cohorts the sync missed, and ends what a cohort gave people who left it.");
        job.Schedule = "45 * * * *";
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        await serviceProvider.GetRequiredService<CohortLearningSync>().CatchUpAsync(cancellationToken);
    }
}
