using CrestApps.OrchardCore.Learning.Moodle.Core.Archives;

namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// A text of an item of the archive.
/// </summary>
public class MoodleArchivePostViewModel
{
    /// <summary>
    /// Gets or sets the text.
    /// </summary>
    public MoodleArchivePost Post { get; set; }

    /// <summary>
    /// Gets or sets who wrote it, or <see langword="null"/> when it is part of the course.
    /// </summary>
    public string Author { get; set; }

    /// <summary>
    /// Gets or sets who wrote the text it answers, when that is not the first one.
    /// </summary>
    public string ParentAuthor { get; set; }

    /// <summary>
    /// Gets or sets the HTML, with the addresses of its files.
    /// </summary>
    public string Html { get; set; }

    /// <summary>
    /// Gets or sets the files the HTML doesn't show.
    /// </summary>
    public IReadOnlyList<MoodleArchiveFile> Files { get; set; } = [];
}
