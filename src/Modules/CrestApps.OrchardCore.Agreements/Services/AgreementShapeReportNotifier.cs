using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;
using OrchardCore.Notifications;
using OrchardCore.Notifications.Models;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Agreements.Services;

/// <summary>
/// Tells the site's administrators how a migration step of agreements went (decision D-19): its report, verified or
/// not, in their notifications.
/// </summary>
internal sealed class AgreementShapeReportNotifier : IAgreementShapeReportObserver
{
    private readonly UserManager<IUser> _users;
    private readonly INotificationService _notifications;

    internal readonly IStringLocalizer S;

    public AgreementShapeReportNotifier(UserManager<IUser> users, INotificationService notifications, IStringLocalizer<AgreementShapeReportNotifier> stringLocalizer)
    {
        _users = users;
        _notifications = notifications;
        S = stringLocalizer;
    }

    public async Task ReportedAsync(string step, bool verified, string summary, CancellationToken cancellationToken = default)
    {
        var message = new NotificationMessage
        {
            Subject = verified
                ? S["Agreements migration step {0} is verified", step]
                : S["Agreements migration step {0} is not verified", step],
            Summary = summary,
            TextBody = verified
                ? S["{0} Agreements now read the new shape.", summary]
                : S["{0} Agreements keep reading their earlier shape until the step verifies; see the log for the differences.", summary],
        };

        foreach (var user in await _users.GetUsersInRoleAsync(global::OrchardCore.OrchardCoreConstants.Roles.Administrator))
        {
            await _notifications.SendAsync(user, message, cancellationToken);
        }
    }
}
