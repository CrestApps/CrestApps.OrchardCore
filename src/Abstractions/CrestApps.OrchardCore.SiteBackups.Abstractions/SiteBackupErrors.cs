namespace CrestApps.OrchardCore.SiteBackups;

/// <summary>
/// Why a backup can't be taken, kept or read. The console shows each of them in words.
/// </summary>
public static class SiteBackupErrors
{
    /// <summary>
    /// The site has another kind of database, or another schema, than when the backup was taken.
    /// </summary>
    public const string DatabaseChanged = "database-changed";

    /// <summary>
    /// No second database could be made for the site.
    /// </summary>
    public const string NoPlace = "no-place";

    /// <summary>
    /// The site was answering requests for too long to be moved to the restored copy.
    /// </summary>
    public const string SiteBusy = "site-busy";

    /// <summary>
    /// The site couldn't be moved to the restored copy.
    /// </summary>
    public const string SwitchFailed = "switch-failed";

    /// <summary>
    /// The site was restored and couldn't be resumed.
    /// </summary>
    public const string ResumeFailed = "resume-failed";

    /// <summary>
    /// The application runs as root, which PostgreSQL refuses for a server it starts.
    /// </summary>
    public const string RunsAsRoot = "runs-as-root";

    /// <summary>
    /// The log of the database server doesn't reach the moment.
    /// </summary>
    public const string MomentUnavailable = "moment-unavailable";

    /// <summary>
    /// The host's configuration has no key that backups are encrypted with.
    /// </summary>
    public const string NoKey = "no-key";

    /// <summary>
    /// A key in the host's configuration is not 32 random bytes as base64.
    /// </summary>
    public const string InvalidKey = "invalid-key";

    /// <summary>
    /// The host's configuration names no folder for backups.
    /// </summary>
    public const string NoFolder = "no-folder";

    /// <summary>
    /// The folder can't be read or written.
    /// </summary>
    public const string FolderUnavailable = "folder-unavailable";

    /// <summary>
    /// The folder holds no backups although there should be some, so its disk is probably not mounted.
    /// </summary>
    public const string FolderEmpty = "folder-empty";

    /// <summary>
    /// There is no room left on a disk.
    /// </summary>
    public const string DiskFull = "disk-full";

    /// <summary>
    /// The site is gone, or is no longer a site of this tenant.
    /// </summary>
    public const string SiteNotFound = "site-not-found";

    /// <summary>
    /// No provider can back up the site's kind of database.
    /// </summary>
    public const string DatabaseNotSupported = "database-not-supported";

    /// <summary>
    /// The site shares its tables' database with other sites by a prefix, so it can't be copied alone.
    /// </summary>
    public const string SharedTables = "shared-tables";

    /// <summary>
    /// The database couldn't be read.
    /// </summary>
    public const string DatabaseUnavailable = "database-unavailable";

    /// <summary>
    /// The server has no client tools that are as new as the database server.
    /// </summary>
    public const string NoDatabaseTools = "no-database-tools";

    /// <summary>
    /// The backup took longer than the host's configuration allows.
    /// </summary>
    public const string TimedOut = "timed-out";

    /// <summary>
    /// The backup is not in the store.
    /// </summary>
    public const string BackupNotFound = "backup-not-found";

    /// <summary>
    /// A part of the backup is missing, cut off or changed, or was encrypted with a key this host doesn't have.
    /// </summary>
    public const string BackupDamaged = "backup-damaged";

    /// <summary>
    /// It failed for another reason, which the log has.
    /// </summary>
    public const string Unexpected = "unexpected";
}
