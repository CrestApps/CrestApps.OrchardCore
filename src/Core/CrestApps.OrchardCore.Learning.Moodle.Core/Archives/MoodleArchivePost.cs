namespace CrestApps.OrchardCore.Learning.Moodle.Core.Archives;

/// <summary>
/// One text of a <see cref="MoodleArchiveItem"/>.
/// </summary>
public sealed class MoodleArchivePost
{
    /// <summary>
    /// Gets or sets its id in Moodle.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the post it answers, or <see langword="null"/>.
    /// </summary>
    public string ParentId { get; set; }

    /// <summary>
    /// Gets or sets the user who wrote it, or <see langword="null"/> when nobody here did.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a person wrote it, rather than the course.
    /// </summary>
    public bool IsOfPerson { get; set; }

    /// <summary>
    /// Gets or sets its title, when it has one of its own.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets the HTML, without anything that runs. Its files are named as <see cref="MoodleFiles.PluginFile"/>.
    /// </summary>
    public string Html { get; set; }

    /// <summary>
    /// Gets or sets when it was written.
    /// </summary>
    public DateTime? WrittenUtc { get; set; }

    /// <summary>
    /// Gets or sets the files that came with it.
    /// </summary>
    public IList<MoodleArchiveFile> Files { get; set; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether the text was removed at the request of the person who wrote it.
    /// </summary>
    public bool IsRemoved { get; set; }
}
