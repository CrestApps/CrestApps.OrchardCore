namespace CrestApps.OrchardCore.SiteBackups.Models;

/// <summary>
/// What a backup holds. It is written last and encrypted, so a backup without one is not a backup.
/// </summary>
public sealed class SiteBackupManifest
{
    /// <summary>
    /// The version of the format this build writes.
    /// </summary>
    public const int CurrentVersion = 1;

    /// <summary>
    /// Gets or sets the version of the format.
    /// </summary>
    public int Version { get; set; } = CurrentVersion;

    /// <summary>
    /// Gets or sets the identifier of the backup.
    /// </summary>
    public string BackupId { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the site.
    /// </summary>
    public string SiteId { get; set; }

    /// <summary>
    /// Gets or sets the name people knew the site by.
    /// </summary>
    public string SiteName { get; set; }

    /// <summary>
    /// Gets or sets the tenant name, which the site's protected values are bound to.
    /// </summary>
    public string TenantName { get; set; }

    /// <summary>
    /// Gets or sets the UTC moment the database was copied.
    /// </summary>
    public DateTime TakenUtc { get; set; }

    /// <summary>
    /// Gets or sets when the backup was complete.
    /// </summary>
    public DateTime CompletedUtc { get; set; }

    /// <summary>
    /// Gets or sets the version of the application that ran the site.
    /// </summary>
    public string BuildVersion { get; set; }

    /// <summary>
    /// Gets or sets whether the keys that protect the site's secrets are among the files. Without them a restored site
    /// can't read its protected settings.
    /// </summary>
    public bool HasDataProtectionKeys { get; set; }

    /// <summary>
    /// Gets or sets the database.
    /// </summary>
    public SiteBackupDatabase Database { get; set; }

    /// <summary>
    /// Gets the files.
    /// </summary>
    public List<SiteBackupFile> Files { get; init; } = [];

    /// <summary>
    /// Gets the files that disappeared or couldn't be read while the backup was taken.
    /// </summary>
    public List<string> MissingFiles { get; init; } = [];

    /// <summary>
    /// Gets the settings of the site, without what the host keeps secret.
    /// </summary>
    public Dictionary<string, string> Settings { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}
