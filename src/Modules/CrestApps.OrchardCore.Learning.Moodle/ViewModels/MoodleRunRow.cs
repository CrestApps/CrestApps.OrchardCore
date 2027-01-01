using CrestApps.OrchardCore.ContentTransfer.Ledger;

namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// One run in the list of a move.
/// </summary>
public class MoodleRunRow
{
    /// <summary>
    /// Gets or sets the run.
    /// </summary>
    public ImportRun Run { get; set; }

    /// <summary>
    /// Gets or sets the name of the person who started it.
    /// </summary>
    public string StartedBy { get; set; }
}
