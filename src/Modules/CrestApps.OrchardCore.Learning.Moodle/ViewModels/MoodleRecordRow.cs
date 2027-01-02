using CrestApps.OrchardCore.ContentTransfer.Ledger;

namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// A record of Moodle in the list of a run.
/// </summary>
public class MoodleRecordRow
{
    /// <summary>
    /// Gets or sets what became of it.
    /// </summary>
    public ImportLedgerEntry Entry { get; set; }

    /// <summary>
    /// Gets or sets the name of its kind.
    /// </summary>
    public string KindTitle { get; set; }

    /// <summary>
    /// Gets or sets the name of its outcome.
    /// </summary>
    public string OutcomeTitle { get; set; }

    /// <summary>
    /// Gets or sets the course it belongs to.
    /// </summary>
    public string CourseTitle { get; set; }

    /// <summary>
    /// Gets or sets why it ended so.
    /// </summary>
    public string Reason { get; set; }
}
