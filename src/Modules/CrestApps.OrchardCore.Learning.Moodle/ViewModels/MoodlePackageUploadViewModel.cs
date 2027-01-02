using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// The form that uploads the files of a package.
/// </summary>
public class MoodlePackageUploadViewModel
{
    /// <summary>
    /// Gets or sets the move, or <see langword="null"/> for the one of the Moodle site the package names.
    /// </summary>
    public string SourceId { get; set; }

    /// <summary>
    /// Gets or sets the package whose files are still missing, or <see langword="null"/> for a new one.
    /// </summary>
    public MoodleSourcePackage Package { get; set; }

    /// <summary>
    /// Gets or sets the largest file the site takes, in bytes. Zero is no limit.
    /// </summary>
    public long MaxFileSize { get; set; }

    /// <summary>
    /// Gets or sets the largest part of a file the site takes in one request, in bytes.
    /// </summary>
    public int MaxChunkSize { get; set; }
}
