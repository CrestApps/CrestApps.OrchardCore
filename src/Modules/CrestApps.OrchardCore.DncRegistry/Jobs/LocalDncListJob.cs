using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.DncRegistry.Jobs;

/// <summary>
/// Imports or deletes one Local DNC list, so a large one never holds up another.
/// </summary>
public sealed class LocalDncListJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs refer to.
    /// </summary>
    public const string Name = "LocalDncList";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromSeconds(30);

    /// <inheritdoc/>
    protected override string LockName => $"{Name}:{ListId}";

    /// <inheritdoc/>
    /// <remarks>
    /// The work is done under a lock of its own, which outlives the one of the job by far.
    /// </remarks>
    protected override bool MeasuresLockUtilization => false;

    private string ListId => Context.GetParameters<LocalDncListJobParameters>().ListId;

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them. It has no schedule: <see cref="LocalDncImportJob"/>
    /// queues its runs.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<LocalDncListJob>("Local DNC list");
        job.Description = LocalizationSource.Create<LocalDncListJob>("Imports one Local DNC list, or resumes its import or deletion.");
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
        => LocalDncImportJob.RecoverAsync(serviceProvider, ListId, run, cancellationToken);
}
