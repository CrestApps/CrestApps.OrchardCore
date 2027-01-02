namespace CrestApps.OrchardCore.Learning.Moodle.Core.Archives;

/// <summary>
/// A file of a <see cref="MoodleArchivePost"/>, kept in the protected area <see cref="MoodleArchiveFiles"/>.
/// </summary>
public sealed class MoodleArchiveFile
{
    /// <summary>
    /// Gets or sets the id in the protected area.
    /// </summary>
    public string FileId { get; set; }

    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string FileName { get; set; }

    /// <summary>
    /// Gets or sets the path the HTML names it by, such as <c>/Exit sign.png</c>.
    /// </summary>
    public string Path { get; set; }

    /// <summary>
    /// Gets or sets how many bytes it has.
    /// </summary>
    public long Size { get; set; }

    /// <summary>
    /// Gets or sets the type of a picture, told by its content, or <see langword="null"/> when it is anything else.
    /// </summary>
    public string ImageType { get; set; }

    /// <summary>
    /// Gets or sets the hash of the content in Moodle, which tells a later run that it has the file.
    /// </summary>
    public string ContentHash { get; set; }
}
