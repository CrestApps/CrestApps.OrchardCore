namespace CrestApps.OrchardCore.Learning.Moodle.SitePackages;

/// <summary>
/// The files of a package.
/// </summary>
public sealed class SitePackageFiles
{
    /// <summary>
    /// Gets or sets how many files are in the package.
    /// </summary>
    public long Count { get; set; }

    /// <summary>
    /// Gets or sets their size in bytes.
    /// </summary>
    public long Size { get; set; }

    /// <summary>
    /// Gets or sets how many files are in an earlier package, and so not in this one.
    /// </summary>
    public long Earlier { get; set; }

    /// <summary>
    /// Gets or sets how many files the rows name and the store of Moodle does not have.
    /// </summary>
    public long Missing { get; set; }
}
