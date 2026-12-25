using CrestApps.OrchardCore.Transactions.Models;

namespace CrestApps.OrchardCore.Checkout.Core.Services;

/// <summary>
/// Counts a declined card payment for the card-testing protection.
/// </summary>
public interface IPaymentDeclineRecorder
{
    /// <summary>
    /// Counts one declined card of a payment attempt. Call it once per decline: on the attempt's transition to
    /// <see cref="PaymentAttemptState.Failed"/> (<see cref="PaymentDeclineRecorder.IsNewDecline"/>), or once per failure
    /// event a provider sends while the attempt stays open, never for a replay. A saved card charged without the payer (a
    /// renewal, a staff charge) is not someone trying cards and is never passed here: a batch of renewals that decline must
    /// not block the customer or raise a store-wide decline spike.
    /// </summary>
    /// <param name="session">The checkout the attempt belongs to.</param>
    /// <param name="attempt">The declined attempt.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task RecordAsync(CheckoutSession session, PaymentAttempt attempt, CancellationToken cancellationToken = default);
}
