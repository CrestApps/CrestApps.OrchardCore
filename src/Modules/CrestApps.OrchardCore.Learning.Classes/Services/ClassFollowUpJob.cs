using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Learning.Classes.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Learning.Classes.Services;

/// <summary>
/// Every two minutes: does again the work on class registrations that did not finish when their appointment changed,
/// such as attendance that met a busy or suspended enrollment, or class meetings that met a busy shift plan.
/// </summary>
internal sealed class ClassFollowUpJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "ClassFollowUp";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(10);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<ClassFollowUpJob>("Learning class follow-ups");
        job.Description = LocalizationSource.Create<ClassFollowUpJob>("Records class attendance and shift plan changes that could not be made at the time.");
        job.Schedule = "*/2 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
        => serviceProvider.GetRequiredService<ClassFollowUps>().RunDueAsync(cancellationToken);
}
