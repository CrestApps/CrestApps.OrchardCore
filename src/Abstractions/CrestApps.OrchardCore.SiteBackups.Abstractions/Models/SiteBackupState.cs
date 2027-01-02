namespace CrestApps.OrchardCore.SiteBackups.Models;

/// <summary>
/// How the backups of a site stand.
/// </summary>
public sealed class SiteBackupState
{
    /// <summary>
    /// Gets or sets the newest complete backup, or <see langword="null"/>.
    /// </summary>
    public SiteBackup Newest { get; set; }

    /// <summary>
    /// Gets or sets the backup that waits or is being taken, or <see langword="null"/>.
    /// </summary>
    public SiteBackup Open { get; set; }

    /// <summary>
    /// Gets or sets the backup that failed since the newest complete one, or <see langword="null"/>.
    /// </summary>
    public SiteBackup Failed { get; set; }
}
