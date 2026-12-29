using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using OrchardCore.Jobs;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.ContentTransfer.Jobs;

/// <summary>
/// Processes one export, so a large one never holds up another.
/// </summary>
public sealed class ExportFileJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs refer to.
    /// </summary>
    public const string Name = "ExportFile";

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
    /// Describes the job: its title and what it does, as the admin shows them. It has no schedule: <see cref="ExportFilesJob"/>
    /// queues its runs.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<ExportFileJob>("File export");
        job.Description = LocalizationSource.Create<ExportFileJob>("Writes the file of one export request.");
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
        => ExportFilesJob.ProcessEntriesAsync(serviceProvider, EntryId, run, cancellationToken);
}
