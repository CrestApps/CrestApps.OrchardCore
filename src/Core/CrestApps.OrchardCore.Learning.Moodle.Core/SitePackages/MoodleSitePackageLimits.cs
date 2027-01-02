namespace CrestApps.OrchardCore.Learning.Moodle.Core.SitePackages;

/// <summary>
/// How much a package of a whole Moodle site may have. The files of the courses count with their own limits when a course
/// is read (see <see cref="MoodleBackupLimits"/>).
/// </summary>
public sealed class MoodleSitePackageLimits
{
    /// <summary>
    /// Gets or sets the most parts.
    /// </summary>
    public int MaxEntries { get; set; } = 5_000_000;

    /// <summary>
    /// Gets or sets the most bytes the parts may have together.
    /// </summary>
    public long MaxExpandedBytes { get; set; } = 500L * 1024 * 1024 * 1024;
}
