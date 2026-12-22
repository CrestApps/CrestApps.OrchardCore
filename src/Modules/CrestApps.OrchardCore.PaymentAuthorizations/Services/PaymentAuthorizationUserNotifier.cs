using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using OrchardCore.Notifications;
using OrchardCore.Notifications.Models;
using OrchardCore.Users.Services;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Services;

/// <summary>
/// Notifies someone through Orchard Core notifications.
/// </summary>
internal sealed class PaymentAuthorizationUserNotifier : IPaymentAuthorizationUserNotifier
{
    private readonly INotificationService _notifications;
    private readonly IUserService _users;

    public PaymentAuthorizationUserNotifier(
        INotificationService notifications,
        IUserService users)
    {
        _notifications = notifications;
        _users = users;
    }

    /// <inheritdoc/>
    public async Task<bool> NotifyAsync(PaymentAuthorizationRecipient recipient, PaymentAuthorization authorization, PaymentAuthorizationMessage message, CancellationToken cancellationToken = default)
    {
        if (await _users.GetUserByUniqueIdAsync(recipient.UserId) is not { } user)
        {
            return false;
        }

        var result = await _notifications.SendAsync(user, new NotificationMessage
        {
            Type = PaymentAuthorizationsConstants.NotificationTypes.Changed,
            ReferenceId = authorization.ItemId,
            Subject = message.Subject,
            Summary = message.Lines[0],
            TextBody = message.ToText(),

            // On the site itself, so it works without the site's address.
            Url = !recipient.CanOpen ? null : $"{PaymentAuthorizationsConstants.MyAuthorizationsPath}/{authorization.ItemId}",
        }, cancellationToken);

        return result.SuccessfulCount > 0;
    }
}
