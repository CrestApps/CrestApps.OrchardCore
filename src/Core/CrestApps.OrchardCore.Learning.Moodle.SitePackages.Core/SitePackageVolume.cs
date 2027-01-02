namespace CrestApps.OrchardCore.Learning.Moodle.SitePackages;

/// <summary>
/// A volume of a package.
/// </summary>
public sealed class SitePackageVolume
{
    /// <summary>
    /// Gets or sets the name of the file.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the size in bytes.
    /// </summary>
    public long Size { get; set; }

    /// <summary>
    /// Gets or sets the SHA-256 of the file, in lower case hexadecimal digits.
    /// </summary>
    public string Sha256 { get; set; }
}
