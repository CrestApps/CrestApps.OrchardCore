using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Learning.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Learning.Services;

/// <summary>
/// Every hour: expires the enrollments whose access ended, and tells the observers about access that ends soon and
/// learners who stopped working on a course.
/// </summary>
public sealed class LearningDailyJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "LearningDaily";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(15);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<LearningDailyJob>("Learning upkeep");
        job.Description = LocalizationSource.Create<LearningDailyJob>("Expires enrollments whose access ended, and raises the access-ending and inactive-learner events.");
        job.Schedule = "15 * * * *";
    }

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        await serviceProvider.GetRequiredService<LearningUpkeep>().RunAsync(cancellationToken);
    }
}
