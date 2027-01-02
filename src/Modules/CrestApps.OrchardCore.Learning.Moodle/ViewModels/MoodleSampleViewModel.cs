using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;

namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// A record as Moodle and the site have it, next to each other.
/// </summary>
public class MoodleSampleViewModel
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
    /// Gets or sets the values.
    /// </summary>
    public IReadOnlyList<MoodleComparedValue> Values { get; set; } = [];

    /// <summary>
    /// Gets or sets its page in Moodle, or <see langword="null"/>.
    /// </summary>
    public string MoodleUrl { get; set; }
}
