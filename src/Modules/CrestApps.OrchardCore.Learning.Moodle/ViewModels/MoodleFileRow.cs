using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// One backup in the list of a move.
/// </summary>
public class MoodleFileRow
{
    /// <summary>
    /// Gets or sets the id of the source.
    /// </summary>
    public string SourceId { get; set; }

    /// <summary>
    /// Gets or sets the backup.
    /// </summary>
    public MoodleSourceFile File { get; set; }

    /// <summary>
    /// Gets or sets whether it may be taken away now.
    /// </summary>
    public bool CanRemove { get; set; }
}
