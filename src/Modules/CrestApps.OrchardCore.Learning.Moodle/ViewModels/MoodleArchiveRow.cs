using CrestApps.OrchardCore.Learning.Moodle.Core.Archives;

namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// An item in the list of the archive.
/// </summary>
public class MoodleArchiveRow
{
    /// <summary>
    /// Gets or sets the item.
    /// </summary>
    public MoodleArchiveItem Item { get; set; }

    /// <summary>
    /// Gets or sets the title to show, which says so when the item has none.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets what kind of activity it is from.
    /// </summary>
    public string KindTitle { get; set; }

    /// <summary>
    /// Gets or sets the course.
    /// </summary>
    public string CourseTitle { get; set; }

    /// <summary>
    /// Gets or sets who wrote it, or <see langword="null"/> when it is part of the course.
    /// </summary>
    public string Author { get; set; }

    /// <summary>
    /// Gets how many answers and comments it has.
    /// </summary>
    public int Replies => Math.Max(0, Item.Posts.Count(post => post.IsOfPerson || post.UserId is not null) - 1);
}
