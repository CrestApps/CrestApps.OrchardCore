namespace CrestApps.OrchardCore.Learning.Moodle.SitePackages;

/// <summary>
/// A manifest, or why a file is none.
/// </summary>
public sealed class SitePackageManifestResult
{
    /// <summary>
    /// Gets the manifest, or <see langword="null"/>.
    /// </summary>
    public SitePackageManifest Manifest { get; init; }

    /// <summary>
    /// Gets the error, one of <see cref="SitePackageErrors"/>, or <see langword="null"/>.
    /// </summary>
    public string Error { get; init; }

    /// <summary>
    /// Gets what the error is about.
    /// </summary>
    public string ErrorDetail { get; init; }
}
