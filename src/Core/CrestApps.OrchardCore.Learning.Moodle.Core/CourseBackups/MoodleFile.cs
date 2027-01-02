namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// A file of a Moodle backup, from <c>files.xml</c>.
/// </summary>
public sealed class MoodleFile
{
    /// <summary>Gets or sets the file id.</summary>
    public string Id { get; set; }

    /// <summary>Gets or sets the SHA-1 hash of its content, which names its content under <c>files/</c>.</summary>
    public string ContentHash { get; set; }

    /// <summary>Gets or sets the context it belongs to.</summary>
    public string ContextId { get; set; }

    /// <summary>Gets or sets the component, such as <c>mod_scorm</c>.</summary>
    public string Component { get; set; }

    /// <summary>Gets or sets the file area, such as <c>package</c> or <c>content</c>.</summary>
    public string FileArea { get; set; }

    /// <summary>Gets or sets its folder within the area.</summary>
    public string FilePath { get; set; }

    /// <summary>Gets or sets the item it belongs to within the area, such as a section id.</summary>
    public string ItemId { get; set; }

    /// <summary>Gets or sets its name.</summary>
    public string FileName { get; set; }

    /// <summary>Gets or sets its size, in bytes.</summary>
    public long FileSize { get; set; }

    /// <summary>Gets or sets its MIME type.</summary>
    public string MimeType { get; set; }

    /// <summary>Gets or sets its sort order; the main file of a resource has the highest.</summary>
    public int SortOrder { get; set; }

    /// <summary>Gets or sets the id of the person who uploaded or handed in the file.</summary>
    public string UserId { get; set; }
}
