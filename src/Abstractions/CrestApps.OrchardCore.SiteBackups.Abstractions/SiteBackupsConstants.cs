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
    /// Feature identifiers.
    /// </summary>
    public static class Features
    {
        /// <summary>
        /// Backs up the sites of a parent tenant.
        /// </summary>
        public const string SiteBackups = "CrestApps.OrchardCore.SiteBackups";
    }

    /// <summary>
    /// The limits of a plan that say how often its sites are backed up and how long the backups are kept.
    /// </summary>
    public static class PlanLimits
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

    /// <summary>
    /// The kinds of databases, by the names Orchard Core gives their providers.
    /// </summary>
    public static class DatabaseProviders
    {
        /// <summary>
        /// A SQLite file.
        /// </summary>
        public const string Sqlite = "Sqlite";

        /// <summary>
        /// A PostgreSQL server.
        /// </summary>
        public const string PostgreSql = "Postgres";
    }
}
