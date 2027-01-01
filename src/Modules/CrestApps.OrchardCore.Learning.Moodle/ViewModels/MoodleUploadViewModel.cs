namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// The form that uploads course backups.
/// </summary>
public class MoodleUploadViewModel
{
    /// <summary>
    /// Gets or sets the id of the source the backups are added to, or <see langword="null"/> to make one.
    /// </summary>
    public string SourceId { get; set; }

    /// <summary>
    /// Gets or sets the size of the largest file that is taken, in bytes, or zero for any.
    /// </summary>
    public long MaxFileSize { get; set; }

    /// <summary>
    /// Gets or sets the size of the parts a file is sent in, in bytes.
    /// </summary>
    public int MaxChunkSize { get; set; }
}
