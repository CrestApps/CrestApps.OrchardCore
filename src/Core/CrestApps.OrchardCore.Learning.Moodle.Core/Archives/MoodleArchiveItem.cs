using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Archives;

/// <summary>
/// Something of a Moodle course that has no place on this site and is kept to be read: a forum topic with its posts, an
/// entry of a glossary or a database, a page of a wiki, or an activity with what is written in it.
/// </summary>
public sealed class MoodleArchiveItem : CatalogItem
{
    /// <summary>
    /// Gets or sets the course here.
    /// </summary>
    public string CourseId { get; set; }

    /// <summary>
    /// Gets or sets the kind of the activity, as Moodle names it. One of <see cref="MoodleArchiveKinds"/>, or any other.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the name of the activity.
    /// </summary>
    public string ActivityTitle { get; set; }

    /// <summary>
    /// Gets or sets the title, or <see langword="null"/> when it was removed with the person who wrote it.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets when it was written.
    /// </summary>
    public DateTime? WrittenUtc { get; set; }

    /// <summary>
    /// Gets or sets what is written in it, in its order.
    /// </summary>
    public IList<MoodleArchivePost> Posts { get; set; } = [];
}
