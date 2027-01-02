using CrestApps.OrchardCore.Learning.Moodle.SitePackages;

namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// The packages in the folder of the server, which need no upload.
/// </summary>
public class MoodleServerPackagesViewModel
{
    /// <summary>
    /// Gets or sets the move to add one to, or <see langword="null"/> for the one of its Moodle site.
    /// </summary>
    public string SourceId { get; set; }

    /// <summary>
    /// Gets or sets the manifests, the newest first.
    /// </summary>
    public IReadOnlyList<SitePackageManifest> Packages { get; set; } = [];
}
