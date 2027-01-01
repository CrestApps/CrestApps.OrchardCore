using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// One run: how far it is and what it did.
/// </summary>
public class MoodleRunViewModel
{
    /// <summary>
    /// Gets or sets the run.
    /// </summary>
    public ImportRun Run { get; set; }

    /// <summary>
    /// Gets or sets the work of the run.
    /// </summary>
    public MoodleRun Work { get; set; }

    /// <summary>
    /// Gets or sets the source it reads, or <see langword="null"/> when it was deleted since.
    /// </summary>
    public MoodleSource Source { get; set; }

    /// <summary>
    /// Gets or sets the name of the person who started it.
    /// </summary>
    public string StartedBy { get; set; }

    /// <summary>
    /// Gets or sets why it stopped, in words, or <see langword="null"/>.
    /// </summary>
    public string StatusReason { get; set; }

    /// <summary>
    /// Gets or sets the stages.
    /// </summary>
    public IReadOnlyList<MoodleRunStageViewModel> Stages { get; set; } = [];

    /// <summary>
    /// Gets or sets whether a stage can be done again.
    /// </summary>
    public bool CanRepeat { get; set; }

    /// <summary>
    /// Gets whether the run is at work or waits for its turn.
    /// </summary>
    public bool IsActive
        => Run.Status is ImportRunStatus.Waiting or ImportRunStatus.Running;
}
