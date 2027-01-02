using CrestApps.OrchardCore.SiteLimits.Core.Services;
using CrestApps.OrchardCore.SiteLimits.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.Notifications;
using OrchardCore.Notifications.Models;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.SiteLimits.Services;

/// <summary>
/// Notifies the administrators of the site.
/// </summary>
public sealed class SiteUsageNotificationSender : ISiteUsageWarningSender
{
    private readonly UserManager<IUser> _users;
    private readonly INotificationService _notifications;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteUsageNotificationSender"/> class.
    /// </summary>
    /// <param name="users">The users.</param>
    /// <param name="notifications">The notifications.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SiteUsageNotificationSender(UserManager<IUser> users, INotificationService notifications, IStringLocalizer<SiteUsageNotificationSender> stringLocalizer)
    {
        _users = users;
        _notifications = notifications;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task SendAsync(SiteUsage usage, ISiteUsageMeter meter, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(usage);
        ArgumentNullException.ThrowIfNull(meter);

        var name = meter.DisplayName.Value;
        var subject = usage.Level == SiteUsageLevel.Reached
            ? S["Limit reached: {0}", name]
            : S["Nearly at the limit: {0}", name];
        var message = new NotificationMessage
        {
            Type = SiteLimitsConstants.LimitNotificationType,
            ReferenceId = meter.Kind,
            Subject = subject,
            Summary = subject,
            TextBody = S["Your site uses {0} of {1}. {2} See 'Settings' > 'Plan and usage'.", meter.Format(usage.Used ?? 0), meter.Format(usage.Limit ?? 0), meter.Description],
        };

        foreach (var user in await _users.GetUsersInRoleAsync(OrchardCoreConstants.Roles.Administrator))
        {
            await _notifications.SendAsync(user, message, cancellationToken);
        }
    }
}
