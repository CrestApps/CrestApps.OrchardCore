using CrestApps.OrchardCore.SiteBackups.Core.Services;
using CrestApps.OrchardCore.SiteBackups.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.SiteBackups.Services;

/// <summary>
/// Says in words why a backup can't be taken or read, and what to do about it.
/// </summary>
public sealed class SiteBackupText
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteBackupText"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SiteBackupText(IStringLocalizer<SiteBackupText> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <summary>
    /// Describes an error.
    /// </summary>
    /// <param name="error">One of <see cref="SiteBackupErrors"/>.</param>
    /// <returns>The text.</returns>
    public LocalizedString Describe(string error)
        => error switch
        {
            SiteBackupErrors.NoKey => S["The configuration of the server has no key to encrypt backups with."],
            SiteBackupErrors.InvalidKey => S["A backup key in the configuration of the server is not 32 random bytes as base64."],
            SiteBackupErrors.NoFolder => S["The configuration of the server names no folder for backups."],
            SiteBackupErrors.FolderUnavailable => S["The folder of the backups can't be read or written."],
            SiteBackupErrors.FolderEmpty => S["The folder of the backups is empty, although there are backups. Its disk is probably not mounted."],
            SiteBackupErrors.DiskFull => S["A disk of the server or of the backups is full."],
            SiteBackupErrors.SiteNotFound => S["The site is gone, or is no longer one of yours."],
            SiteBackupErrors.DatabaseNotSupported => S["Backups are available for sites on SQLite and PostgreSQL."],
            SiteBackupErrors.SharedTables => S["The site shares a database with other sites, and its tables differ only by the start of their names. Such a site can't be backed up by itself."],
            SiteBackupErrors.DatabaseUnavailable => S["The database of the site couldn't be read."],
            SiteBackupErrors.NoDatabaseTools => S["The server has no PostgreSQL client tools that are as new as the database server."],
            SiteBackupErrors.TimedOut => S["It took longer than the configuration of the server allows."],
            SiteBackupErrors.BackupNotFound => S["The backup is no longer in its folder."],
            SiteBackupErrors.DatabaseChanged => S["The site has another kind of database than when the backup was taken."],
            SiteBackupErrors.NoPlace => S["The database server has no room for a second database of the site, or the configuration names no pool for it."],
            SiteBackupErrors.SiteBusy => S["The site was busy for more than a minute, so it wasn't exchanged. Try again at a quieter time."],
            SiteBackupErrors.SwitchFailed => S["The restored copy was complete, but the site couldn't be moved to it. The log of the server says more."],
            SiteBackupErrors.ResumeFailed => S["The site was restored, but it couldn't be started. Resume it from the list."],
            SiteBackupErrors.RunsAsRoot => S["The application runs as the user 'root'. PostgreSQL can recover a moment only under another user."],
            SiteBackupErrors.MomentUnavailable => S["The log of the database server doesn't reach this moment. For one just now, try again in a few minutes."],
            SiteBackupErrors.BackupDamaged => S["A part of the backup is missing or was changed, or its key is no longer in the configuration of the server."],
            _ => S["Something unexpected went wrong. The log of the server says more."],
        };

    /// <summary>
    /// Says how far a restore is.
    /// </summary>
    /// <param name="stage">The stage.</param>
    /// <returns>The text.</returns>
    public LocalizedString Describe(SiteRestoreStage stage)
        => stage switch
        {
            SiteRestoreStage.Database => S["Bringing back the database"],
            SiteRestoreStage.Files => S["Bringing back the files"],
            SiteRestoreStage.Switching => S["Exchanging the site"],
            SiteRestoreStage.Done => S["Done"],
            _ => S["Waiting"],
        };

    /// <summary>
    /// Says how often a site is backed up.
    /// </summary>
    /// <param name="plan">The plan of the site.</param>
    /// <returns>The sentence.</returns>
    public LocalizedString DescribeSchedule(SiteBackupPlan plan)
        => plan.Every is { } every
            ? S.Plural((int)every.TotalHours, "This site is backed up every hour.", "This site is backed up every {0} hours.")
            : S["This site is backed up only when you ask for it."];

    /// <summary>
    /// Says how long backups are kept, as a list of the steps in which they are thinned out.
    /// </summary>
    /// <param name="retention">How long they are kept.</param>
    /// <returns>The list, without the steps that keep nothing.</returns>
    public string DescribeRetention(SiteBackupRetention retention)
    {
        var steps = new List<string> { S.Plural(retention.AllDays, "every backup for 1 day", "every backup for {0} days").Value };

        if (retention.Days > retention.AllDays)
        {
            steps.Add(S.Plural(retention.Days, "one a day for 1 day", "one a day for {0} days").Value);
        }

        if (retention.Weeks > 0)
        {
            steps.Add(S.Plural(retention.Weeks, "one a week for 1 week", "one a week for {0} weeks").Value);
        }

        if (retention.Months > 0)
        {
            steps.Add(S.Plural(retention.Months, "one a month for 1 month", "one a month for {0} months").Value);
        }

        return string.Join(", ", steps);
    }
}
