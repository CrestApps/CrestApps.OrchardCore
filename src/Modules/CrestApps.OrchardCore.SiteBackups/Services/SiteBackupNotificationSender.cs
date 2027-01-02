using CrestApps.OrchardCore.SiteBackups.Core.Services;
using CrestApps.OrchardCore.SiteBackups.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.Notifications;
using OrchardCore.Notifications.Models;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.SiteBackups.Services;

/// <summary>
/// Notifies the administrators of the parent tenant of a backup that failed.
/// </summary>
internal sealed class SiteBackupNotificationSender : ISiteBackupAlertSender
{
    private readonly UserManager<IUser> _users;
    private readonly INotificationService _notifications;
    private readonly SiteBackupText _text;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteBackupNotificationSender"/> class.
    /// </summary>
    /// <param name="users">The users.</param>
    /// <param name="notifications">Sends the notifications.</param>
    /// <param name="text">Says why it failed.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SiteBackupNotificationSender(
        UserManager<IUser> users,
        INotificationService notifications,
        SiteBackupText text,
        IStringLocalizer<SiteBackupNotificationSender> stringLocalizer)
    {
        _users = users;
        _notifications = notifications;
        _text = text;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task SendFailedAsync(SiteBackup backup, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(backup);

        await SendAsync(
            backup.SiteId,
            S["Backup of {0} failed", backup.SiteName],
            S["{0} It is tried again in a few hours. The older backups are still there.", _text.Describe(backup.Error)],
            cancellationToken);
    }

    /// <inheritdoc/>
    public async Task SendDrillFailedAsync(SiteRestore drill, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(drill);

        await SendAsync(
            drill.SiteId,
            S["A backup of {0} couldn't be brought back", drill.SiteName],
            S["The weekly trial restored it beside the site, and that failed. {0} The site itself is fine. Take a new backup and have the cause looked at, as its backups may be of no use.", _text.Describe(drill.Error)],
            cancellationToken);
    }

    private async Task SendAsync(string siteId, string subject, string body, CancellationToken cancellationToken)
    {
        var message = new NotificationMessage
        {
            Type = SiteBackupsConstants.NotificationType,
            ReferenceId = siteId,
            Subject = subject,
            Summary = subject,
            TextBody = body,
        };

        foreach (var user in await _users.GetUsersInRoleAsync(OrchardCoreConstants.Roles.Administrator))
        {
            await _notifications.SendAsync(user, message, cancellationToken);
        }
    }
}
