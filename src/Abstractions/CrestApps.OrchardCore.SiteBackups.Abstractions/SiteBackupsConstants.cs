namespace CrestApps.OrchardCore.SiteBackups;

/// <summary>
/// Names of the Site Backups block.
/// </summary>
public static class SiteBackupsConstants
{
    /// <summary>
    /// The collection the records of backups are kept in.
    /// </summary>
    public const string CollectionName = "SiteBackup";

    /// <summary>
    /// The collection the records of restores are in.
    /// </summary>
    public const string RestoreCollectionName = "SiteRestore";

    /// <summary>
    /// The section of the host's configuration, in the OrchardCore section of the host or a tenant.
    /// </summary>
    public const string ConfigurationSection = "CrestApps:SiteBackups";

    /// <summary>
    /// The type of the notifications about backups that fail.
    /// </summary>
    public const string NotificationType = "SiteBackups";

    /// <summary>
    /// The feature that backs up the sites of a parent tenant.
    /// </summary>
    public const string Feature = "CrestApps.OrchardCore.SiteBackups";
}
