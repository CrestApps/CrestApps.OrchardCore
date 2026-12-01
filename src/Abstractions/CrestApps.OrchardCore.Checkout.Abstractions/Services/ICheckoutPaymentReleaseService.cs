namespace CrestApps.OrchardCore.Checkout.Services;

/// <summary>
/// Sets aside the payments begun for a checkout before it is edited. A payment is begun for the total of the moment; a
/// buyer who then changes shipping, a code or a balance must pay the new total, so the old payment is canceled at the
/// provider and superseded, which kills its client secret.
/// </summary>
public interface ICheckoutPaymentReleaseService
{
    /// <summary>
    /// Cancels and supersedes every live payment of the checkout, under the checkout's lock.
    /// </summary>
    /// <param name="sessionId">The checkout session.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the edit may go ahead.</returns>
    Task<CheckoutPaymentReleaseResult> ReleaseAsync(string sessionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Starts an edit of the checkout: takes the checkout's lock, the one a payment is begun under, and holds it until the
    /// edit is committed or disposed. Call <see cref="ICheckoutPaymentEdit.ReleaseAsync"/> to set the live payments aside
    /// once the caller knows the checkout is its own, apply the edit, then call
    /// <see cref="ICheckoutPaymentEdit.CommitAsync"/> before anything that begins or completes a payment for the checkout.
    /// No payment can be begun for the old total between the release and the save.
    /// </summary>
    /// <param name="sessionId">The checkout session.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The edit. Check <see cref="ICheckoutPaymentEdit.Result"/> before applying it.</returns>
    Task<ICheckoutPaymentEdit> BeginEditAsync(string sessionId, CancellationToken cancellationToken = default);
}
