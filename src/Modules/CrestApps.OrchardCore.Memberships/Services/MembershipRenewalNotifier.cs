using CrestApps.OrchardCore.Memberships.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using OrchardCore.Notifications;
using OrchardCore.Notifications.Models;
using OrchardCore.Users.Services;

namespace CrestApps.OrchardCore.Memberships.Services;

/// <summary>
/// Tells a membership's buyer, through Orchard Core notifications, that it is about to end, with a link to their
/// memberships, where they can renew it.
/// </summary>
internal sealed class MembershipRenewalNotifier : IMembershipObserver
{
    private readonly INotificationService _notifications;
    private readonly IUserService _users;
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    public MembershipRenewalNotifier(
        INotificationService notifications,
        IUserService users,
        ILocalClock localClock,
        IStringLocalizer<MembershipRenewalNotifier> stringLocalizer)
    {
        _notifications = notifications;
        _users = users;
        _localClock = localClock;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task RenewalDueAsync(Membership membership, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(membership);

        if (membership.EndsUtc is not { } ends ||
            string.IsNullOrEmpty(membership.UserId) ||
            await _users.GetUserByUniqueIdAsync(membership.UserId) is not { } user)
        {
            return;
        }

        var endDate = (await _localClock.ConvertToLocalAsync(DateTime.SpecifyKind(ends, DateTimeKind.Utc))).DateTime.ToString("D", System.Globalization.CultureInfo.CurrentCulture);

        await _notifications.SendAsync(user, new NotificationMessage
        {
            Type = MembershipsConstants.NotificationTypes.RenewalDue,
            ReferenceId = membership.ItemId,
            Subject = S["Your {0} membership ends on {1}", membership.Title, endDate],
            Summary = S["Renew it to keep it going."],
            TextBody = S["Your {0} membership ends on {1}. Renew it from your memberships to keep it going without a break.", membership.Title, endDate],
            Url = "~/account/memberships",
        }, cancellationToken);
    }
}
