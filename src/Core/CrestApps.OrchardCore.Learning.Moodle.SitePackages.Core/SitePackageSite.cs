namespace CrestApps.OrchardCore.Learning.Moodle.SitePackages;

/// <summary>
/// The Moodle site of a package.
/// </summary>
public sealed class SitePackageSite
{
    /// <summary>
    /// Gets or sets the address.
    /// </summary>
    public string WwwRoot { get; set; }

    /// <summary>
    /// Gets or sets the hash of the site's identifier, as the course backups of the site carry it.
    /// </summary>
    public string IdentifierHash { get; set; }

    /// <summary>
    /// Gets or sets the release, such as <c>4.5.1 (Build: 20241202)</c>.
    /// </summary>
    public string Release { get; set; }
}
