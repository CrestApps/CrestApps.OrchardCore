namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// The page of an item of the archive.
/// </summary>
public class MoodleArchiveItemViewModel
{
    /// <summary>
    /// Gets or sets the item.
    /// </summary>
    public MoodleArchiveRow Row { get; set; }

    /// <summary>
    /// Gets or sets its texts.
    /// </summary>
    public IReadOnlyList<MoodleArchivePostViewModel> Posts { get; set; } = [];
}
