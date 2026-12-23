using CrestApps.OrchardCore.PaymentAuthorizations.Models;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Services;

/// <summary>
/// Notifies someone who has an account. There is one only while Orchard Core's Notifications feature is on. It never takes
/// the place of the e-mail: Orchard Core counts what it sent without saying which way it went, a text message can't hold an
/// authorization, and its notification center lists only the first line.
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
    /// <returns><see langword="false"/> when the user no longer exists.</returns>
    Task<bool> NotifyAsync(PaymentAuthorizationRecipient recipient, PaymentAuthorization authorization, PaymentAuthorizationMessage message, CancellationToken cancellationToken = default);
}
