using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using OrchardCore.Notifications;
using OrchardCore.Notifications.Models;
using OrchardCore.Users;
using OrchardCore.Users.Services;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Services;

/// <summary>
/// Notifies someone through Orchard Core notifications.
/// </summary>
internal sealed class PaymentAuthorizationUserNotifier : IPaymentAuthorizationUserNotifier
{
    private readonly INotificationService _notifications;
    private readonly IUserService _users;
    private readonly IUserClaimsPrincipalFactory<IUser> _principals;
    private readonly IAuthorizationService _authorizationService;

    public PaymentAuthorizationUserNotifier(
        INotificationService notifications,
        IUserService users,
        IUserClaimsPrincipalFactory<IUser> principals,
        IAuthorizationService authorizationService)
    {
        _notifications = notifications;
        _users = users;
        _principals = principals;
        _authorizationService = authorizationService;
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

        // Orchard Core keeps every notification in the user's notification center, also when no way to send it is on or the
        // user turned them all off. Someone who can't open that center gets the copy by e-mail.
        return result.SuccessfulCount > 0
            || await _authorizationService.AuthorizeAsync(await _principals.CreateAsync(user), NotificationPermissions.ManageNotifications);
    }
}
