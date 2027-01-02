namespace CrestApps.OrchardCore.SiteBackups.Models;

/// <summary>
/// What a site is restored to.
/// </summary>
public enum SiteRestoreKind
{
    /// <summary>
    /// A backup.
    /// </summary>
    Backup,

    /// <summary>
    /// A moment between two backups, from the log of the database server.
    /// </summary>
    Moment,

    /// <summary>
    /// What the site was before it was restored.
    /// </summary>
    Previous,

    /// <summary>
    /// A trial: a backup is brought back beside the site, compared and removed again.
    /// </summary>
    Drill,
}
