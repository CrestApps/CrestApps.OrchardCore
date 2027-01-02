namespace CrestApps.OrchardCore.SiteBackups.Models;

/// <summary>
/// Why a backup was taken.
/// </summary>
public enum SiteBackupReason
{
    /// <summary>
    /// It was due.
    /// </summary>
    Scheduled,

    /// <summary>
    /// A person asked for it. Backups a person asked for are kept as long as the daily ones.
    /// </summary>
    Requested,
}
