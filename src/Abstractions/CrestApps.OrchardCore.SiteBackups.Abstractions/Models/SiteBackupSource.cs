namespace CrestApps.OrchardCore.SiteBackups.Models;

/// <summary>
/// One site, as it has to be known to copy it. It holds the site's connection string, so it is never shown, stored or
/// logged.
/// </summary>
public sealed class SiteBackupSource
{
    /// <summary>
    /// Gets or sets the identifier of the site, which stays the same when the site is renamed or restored.
    /// </summary>
    public string SiteId { get; set; }

    /// <summary>
    /// Gets or sets the name people know the site by.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the tenant name. The site's protected values can be read only under the same name.
    /// </summary>
    public string TenantName { get; set; }

    /// <summary>
    /// Gets or sets the folder of the site's files.
    /// </summary>
    public string Folder { get; set; }

    /// <summary>
    /// Gets or sets the site's database.
    /// </summary>
    public SiteDatabase Database { get; set; }

    /// <summary>
    /// Gets the settings of the site that a restored copy needs. Nothing the host keeps secret is among them.
    /// </summary>
    public Dictionary<string, string> Settings { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}
