using CrestApps.Core.Models;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Plans;
using CrestApps.OrchardCore.WorkQueues;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// The work of one run from Moodle: what it reads and how far it is. Its id is that of the import run in the ledger,
/// which says who started it and where it stands.
/// </summary>
public sealed class MoodleRun : CatalogItem, ILeasedWorkItem
{
    /// <summary>
    /// Gets or sets the id of the source it reads.
    /// </summary>
    public string SourceId { get; set; }

    /// <summary>
    /// Gets or sets whether it compares what Moodle has with what is here now, instead of carrying it.
    /// </summary>
    public bool IsComparison { get; set; }

    /// <summary>
    /// Gets or sets the version of the saved answers it uses, or zero when nobody answered anything yet.
    /// </summary>
    public int MappingVersion { get; set; }

    /// <summary>
    /// Gets or sets the answers as they were when the run began, with the suggested one for each question nobody
    /// answered. Changing the answers later never changes a run.
    /// </summary>
    public MoodleAnswers Answers { get; set; } = new();

    /// <summary>
    /// Gets or sets the stages, in their order.
    /// </summary>
    public IList<MoodleRunStage> Stages { get; set; } = [];

    /// <summary>
    /// Gets or sets how many failed records a person accepted by resuming the run after it stopped itself.
    /// </summary>
    public long AcceptedFailures { get; set; }

    /// <summary>
    /// Gets or sets what a dry run found that the move needs of the plan of this site. Empty while it runs, and on a
    /// site that can't have a plan.
    /// </summary>
    public IList<MoodleNeed> Needs { get; set; } = [];

    /// <inheritdoc/>
    public LeasedWorkItemStatus Status { get; set; }

    /// <inheritdoc/>
    public string OwnerToken { get; set; }

    /// <inheritdoc/>
    public long FenceToken { get; set; }

    /// <inheritdoc/>
    public int AttemptCount { get; set; }

    /// <inheritdoc/>
    public DateTime NextAttemptUtc { get; set; }

    /// <inheritdoc/>
    public string LastError { get; set; }

    /// <summary>
    /// Finds a stage.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The stage, or <see langword="null"/>.</returns>
    public MoodleRunStage FindStage(string kind)
        => Stages.FirstOrDefault(stage => string.Equals(stage.Kind, kind, StringComparison.Ordinal));
}
