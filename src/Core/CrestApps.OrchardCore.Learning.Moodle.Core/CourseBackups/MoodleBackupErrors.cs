namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// Why a Moodle course backup could not be read.
/// </summary>
public static class MoodleBackupErrors
{
    /// <summary>
    /// The file is neither a zip archive nor a gzip-compressed tar archive.
    /// </summary>
    public const string NotAnArchive = "NotAnArchive";

    /// <summary>
    /// The archive was refused by the safe extraction rules; the detail says which rule.
    /// </summary>
    public const string UnsafeArchive = "UnsafeArchive";

    /// <summary>
    /// The archive has no <c>moodle_backup.xml</c> at its root.
    /// </summary>
    public const string NoBackupFile = "NoBackupFile";

    /// <summary>
    /// An XML file of the backup is not well-formed, has a DTD or is too large; the detail names the file.
    /// </summary>
    public const string InvalidXml = "InvalidXml";

    /// <summary>
    /// The backup is not of a whole course (an activity or a section backup).
    /// </summary>
    public const string NotACourse = "NotACourse";

    /// <summary>
    /// The backups are of more than one Moodle site. Their ids mean different things, so they can't be one source.
    /// </summary>
    public const string SeveralSites = "SeveralSites";
}
