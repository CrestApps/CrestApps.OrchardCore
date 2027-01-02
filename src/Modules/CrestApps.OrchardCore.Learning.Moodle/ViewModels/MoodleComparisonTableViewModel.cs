using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;

namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// The counts of a comparison as a table.
/// </summary>
public class MoodleComparisonTableViewModel
{
    /// <summary>
    /// Gets or sets the comparison the kinds link to, or <see langword="null"/> for a table without links.
    /// </summary>
    public string RunId { get; set; }

    /// <summary>
    /// Gets or sets the counts of each kind of record.
    /// </summary>
    public IEnumerable<MoodleComparisonCounts> Counts { get; set; } = [];

    /// <summary>
    /// Gets or sets what each kind is called.
    /// </summary>
    public IReadOnlyDictionary<string, string> Titles { get; set; } = new Dictionary<string, string>();
}
