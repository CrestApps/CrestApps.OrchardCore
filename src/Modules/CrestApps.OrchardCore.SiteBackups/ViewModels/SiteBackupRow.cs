using CrestApps.OrchardCore.SiteBackups.Models;

namespace CrestApps.OrchardCore.SiteBackups.ViewModels;

/// <summary>
/// A backup in the list of a site.
/// </summary>
public sealed class SiteBackupRow
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SiteBackupRow"/> class.
    /// </summary>
    /// <param name="backup">The backup.</param>
    /// <param name="error">Why it failed, in words, or <see langword="null"/>.</param>
    public SiteBackupRow(SiteBackup backup, string error)
    {
        Backup = backup;
        Error = error;
    }

    /// <summary>
    /// Gets the backup.
    /// </summary>
    public SiteBackup Backup { get; }

    /// <summary>
    /// Gets why it failed, in words.
    /// </summary>
    public string Error { get; }

    /// <summary>
    /// Gets whether it is being taken right now.
    /// </summary>
    public bool IsBeingTaken => Backup.Status == WorkQueues.LeasedWorkItemStatus.Claimed;
}
