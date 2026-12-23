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

        await _notifications.SendAsync(user, new NotificationMessage
        {
            Type = PaymentAuthorizationsConstants.NotificationTypes.Changed,
            ReferenceId = authorization.ItemId,
            Subject = message.NoticeSubject,
            Summary = message.Notice,

            // Short, because it goes out as a text message to someone who chose that. The e-mail has the whole text.
            TextBody = message.ToNotice(),

            // On the site itself, so it works without the site's address.
            Url = !recipient.CanOpen ? null : PaymentAuthorizationsConstants.GetMyAuthorizationPath(authorization.ItemId),
        }, cancellationToken);

        return true;
    }
}
