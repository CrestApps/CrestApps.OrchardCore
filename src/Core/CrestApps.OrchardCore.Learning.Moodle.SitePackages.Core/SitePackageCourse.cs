namespace CrestApps.OrchardCore.Learning.Moodle.SitePackages;

/// <summary>
/// A course a package has a backup of.
/// </summary>
public sealed class SitePackageCourse
{
    /// <summary>
    /// Gets or sets the id in Moodle.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the short name.
    /// </summary>
    public string ShortName { get; set; }

    /// <summary>
    /// Gets or sets the full name.
    /// </summary>
    public string FullName { get; set; }

    /// <summary>
    /// Gets or sets when the backup was made.
    /// </summary>
    public DateTime MadeUtc { get; set; }

    /// <summary>
    /// Gets or sets the size of the backup in bytes.
    /// </summary>
    public long Size { get; set; }

    /// <summary>
    /// Gets or sets why there is no backup of the course, or <see langword="null"/>.
    /// </summary>
    public string Failure { get; set; }
}
