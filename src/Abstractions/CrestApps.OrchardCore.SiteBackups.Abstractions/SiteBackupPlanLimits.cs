namespace CrestApps.OrchardCore.SiteBackups;

/// <summary>
/// The limits of a plan that say how often its sites are backed up and how long the backups are kept.
/// </summary>
public static class SiteBackupPlanLimits
{
    /// <summary>
    /// The hours between two backups of a site. 0 means that the sites of the plan are not backed up on their own.
    /// </summary>
    public const string BackupEveryHours = "BackupEveryHours";

    /// <summary>
    /// The days one backup of each day is kept.
    /// </summary>
    public const string BackupKeepDays = "BackupKeepDays";
}
