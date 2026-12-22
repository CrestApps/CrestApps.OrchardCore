using CrestApps.OrchardCore.PaymentAuthorizations.Models;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Services;

/// <summary>
/// Notifies a signer who has an account. There is one only while Orchard Core's Notifications feature is on.
/// </summary>
internal interface IPaymentAuthorizationUserNotifier
{
    /// <summary>
    /// Sends a notification.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="authorization">The authorization it is about.</param>
    /// <param name="message">The message.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns><see langword="false"/> when the user no longer exists.</returns>
    Task<bool> NotifyAsync(string userId, PaymentAuthorization authorization, PaymentAuthorizationMessage message, CancellationToken cancellationToken = default);
}
