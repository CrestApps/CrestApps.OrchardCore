using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;
using OrchardCore.Notifications;
using OrchardCore.Notifications.Models;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Agreements.Services;

/// <summary>
/// Tells the site's administrators, in plain words, when an upgrade of agreements (decision D-19) changed agreements or
/// needs a look. A run that changed nothing and found nothing wrong, such as on a new site, tells nobody: its technical
/// report stays in the log.
/// </summary>
internal sealed class AgreementShapeReportNotifier : IAgreementShapeReportObserver
{
    /// <summary>
    /// The name of the Tickets step that writes coverage rules from ticket terms.
    /// </summary>
    internal const string TicketCoverageStep = "Tickets.AgreementCoverageFromTerms";

    /// <summary>
    /// The name of the step that writes entitlements from agreements' hours.
    /// </summary>
    internal const string EntitlementsStep = "Agreements.EntitlementsFromHours";

    private readonly UserManager<IUser> _users;
    private readonly INotificationService _notifications;

    internal readonly IStringLocalizer S;

    public AgreementShapeReportNotifier(UserManager<IUser> users, INotificationService notifications, IStringLocalizer<AgreementShapeReportNotifier> stringLocalizer)
    {
        _users = users;
        _notifications = notifications;
        S = stringLocalizer;
    }

    public async Task ReportedAsync(AgreementShapeStepResult result, CancellationToken cancellationToken = default)
    {
        if (result is null || !result.NeedsAttention)
        {
            return;
        }

        var message = BuildMessage(result);

        foreach (var user in await _users.GetUsersInRoleAsync(global::OrchardCore.OrchardCoreConstants.Roles.Administrator))
        {
            await _notifications.SendAsync(user, message, cancellationToken);
        }
    }

    internal NotificationMessage BuildMessage(AgreementShapeStepResult result)
    {
        var what = result.Step switch
        {
            EntitlementsStep => S["the hours of agreements were moved into entitlements"],
            TicketCoverageStep => S["the ticket terms of agreements were turned into coverage rules"],
            _ => S["agreements were moved to a newer format"],
        };

        if (result.Verified && result.Different == 0)
        {
            var subject = S.Plural(result.Written, "1 agreement was upgraded", "{0} agreements were upgraded");

            return new NotificationMessage
            {
                Subject = subject,
                Summary = subject,
                TextBody = S["After a site update, {0}. They work as before; nothing needs doing.", what],
            };
        }

        var attention = S["Some agreements need a look after a site update"];

        return new NotificationMessage
        {
            Subject = attention,
            Summary = attention,
            TextBody = S["After a site update, {0}, but the result for some of them did not match what they had before. Those agreements keep working the way they did until this is sorted out; the site log lists which ones.", what],
        };
    }
}
