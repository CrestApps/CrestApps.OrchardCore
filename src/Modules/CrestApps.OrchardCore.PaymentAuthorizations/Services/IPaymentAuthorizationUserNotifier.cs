using CrestApps.OrchardCore.PaymentAuthorizations.Models;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Services;

/// <summary>
/// Notifies someone who has an account. There is one only while Orchard Core's Notifications feature is on.
/// </summary>
internal interface IPaymentAuthorizationUserNotifier
{
    /// <summary>
    /// Sends a notification.
    /// </summary>
    /// <param name="recipient">The person, with their account.</param>
    /// <param name="authorization">The authorization it is about.</param>
    /// <param name="message">The message.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns><see langword="false"/> when it reached them in no way: the user no longer exists, or it was sent in no way and they can't open the notification center.</returns>
    Task<bool> NotifyAsync(PaymentAuthorizationRecipient recipient, PaymentAuthorization authorization, PaymentAuthorizationMessage message, CancellationToken cancellationToken = default);
}
