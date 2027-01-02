using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// A package in the list of a move.
/// </summary>
public class MoodlePackageRow
{
    /// <summary>
    /// Gets or sets the move it belongs to.
    /// </summary>
    public string SourceId { get; set; }

    /// <summary>
    /// Gets or sets the package.
    /// </summary>
    public MoodleSourcePackage Package { get; set; }

    /// <summary>
    /// Gets or sets whether a run reads this one.
    /// </summary>
    public bool IsCurrent { get; set; }

    /// <summary>
    /// Gets or sets whether it can be removed now.
    /// </summary>
    public bool CanRemove { get; set; }
}
