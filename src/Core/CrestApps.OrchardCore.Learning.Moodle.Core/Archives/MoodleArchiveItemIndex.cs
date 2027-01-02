using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Archives;

/// <summary>
/// Finds items of the archive by their course, kind and text.
/// </summary>
public sealed class MoodleArchiveItemIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the course.
    /// </summary>
    public string CourseId { get; set; }

    /// <summary>
    /// Gets or sets the kind of the activity.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets when it was written.
    /// </summary>
    public DateTime? WrittenUtc { get; set; }

    /// <summary>
    /// Gets or sets every word of it in lower case.
    /// </summary>
    public string SearchText { get; set; }
}
