using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.ContentTransfer.Jobs;

/// <summary>
/// Processes one import, so a large file never holds up another one.
/// </summary>
public sealed class ImportFileJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs refer to.
    /// </summary>
    public const string Name = "ImportFile";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromSeconds(30);

    /// <inheritdoc/>
    protected override string LockName => $"{Name}:{EntryId}";

    /// <inheritdoc/>
    /// <remarks>
    /// The work is done under a lock of its own, which outlives the one of the job by far.
    /// </remarks>
    protected override bool MeasuresLockUtilization => false;

    private string EntryId => Context.GetParameters<ContentTransferEntryJobParameters>().EntryId;

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them. It has no schedule: <see cref="ImportFilesJob"/>
    /// queues its runs.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<ImportFileJob>("File import");
        job.Description = LocalizationSource.Create<ImportFileJob>("Imports one file, or resumes its import after a restart.");
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
        => ImportFilesJob.ProcessEntriesAsync(serviceProvider, EntryId, run, cancellationToken);
}
