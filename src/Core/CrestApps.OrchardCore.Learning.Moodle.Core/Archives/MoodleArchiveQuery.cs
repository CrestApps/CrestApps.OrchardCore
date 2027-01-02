namespace CrestApps.OrchardCore.Learning.Moodle.Core.Archives;

/// <summary>
/// Which items of the archive to list.
/// </summary>
public sealed class MoodleArchiveQuery
{
    /// <summary>
    /// Gets or sets the courses a person may see, or <see langword="null"/> for every course.
    /// </summary>
    public IReadOnlyCollection<string> CourseIds { get; set; }

    /// <summary>
    /// Gets or sets the course.
    /// </summary>
    public string CourseId { get; set; }

    /// <summary>
    /// Gets or sets the kind of the activity.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets a text that is in it.
    /// </summary>
    public string Text { get; set; }
}
