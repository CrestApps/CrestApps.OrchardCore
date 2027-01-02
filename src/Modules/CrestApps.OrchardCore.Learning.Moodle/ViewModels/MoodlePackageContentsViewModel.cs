using CrestApps.OrchardCore.Learning.Moodle.SitePackages;

namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// What a package has, and what the exporter could not put in it.
/// </summary>
public class MoodlePackageContentsViewModel
{
    /// <summary>
    /// Gets or sets the manifest.
    /// </summary>
    public SitePackageManifest Manifest { get; set; }

    /// <summary>
    /// Gets or sets how many people it has.
    /// </summary>
    public long People { get; set; }

    /// <summary>
    /// Gets or sets how many records it has.
    /// </summary>
    public long Records { get; set; }

    /// <summary>
    /// Gets or sets the courses whose content is missing.
    /// </summary>
    public IReadOnlyList<SitePackageCourse> CoursesWithoutContent { get; set; } = [];

    /// <summary>
    /// Gets or sets how many rows of other tables stay in Moodle, by what they are.
    /// </summary>
    public IReadOnlyList<KeyValuePair<string, long>> Left { get; set; } = [];
}
