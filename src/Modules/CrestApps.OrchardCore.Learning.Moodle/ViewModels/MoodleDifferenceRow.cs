using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;

namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// A record that differs between Moodle and the site.
/// </summary>
public class MoodleDifferenceRow
{
    /// <summary>
    /// Gets or sets what the comparison wrote down.
    /// </summary>
    public ImportLedgerEntry Entry { get; set; }

    /// <summary>
    /// Gets or sets what the kind is called.
    /// </summary>
    public string KindTitle { get; set; }

    /// <summary>
    /// Gets or sets the title of the course it belongs to.
    /// </summary>
    public string CourseTitle { get; set; }

    /// <summary>
    /// Gets or sets what was found, when there are no values to show.
    /// </summary>
    public string Reason { get; set; }

    /// <summary>
    /// Gets or sets the values that differ.
    /// </summary>
    public IReadOnlyList<MoodleComparedValue> Values { get; set; } = [];

    /// <summary>
    /// Gets or sets who accepted it and why, or <see langword="null"/>.
    /// </summary>
    public MoodleAcceptance Acceptance { get; set; }

    /// <summary>
    /// Gets or sets the name of who accepted it.
    /// </summary>
    public string AcceptedBy { get; set; }

    /// <summary>
    /// Gets or sets whether it can be ticked.
    /// </summary>
    public bool CanSelect { get; set; }

    /// <summary>
    /// Gets the value its check box posts.
    /// </summary>
    public string Key => Entry.SourceKind + "|" + Entry.SourceId;
}
