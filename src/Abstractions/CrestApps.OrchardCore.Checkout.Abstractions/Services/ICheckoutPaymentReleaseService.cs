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

    /// <summary>
    /// Starts an edit of the caller's own checkout. <paramref name="findOwned"/>, the caller's ownership-checked lookup, is
    /// asked first without the lock, so a checkout that isn't the caller's (or is over) never touches it: a stranger who
    /// knows a checkout's id can't keep its lock busy and make the owner's payment wait. Then the lock is taken, as by
    /// <see cref="BeginEditAsync(string, CancellationToken)"/>, and the checkout is read again, afresh, into
    /// <see cref="ICheckoutPaymentEdit.Session"/>: what a payment begun meanwhile left on it is what the edit sees.
    /// </summary>
    /// <param name="sessionId">The checkout session.</param>
    /// <param name="findOwned">Finds the checkout when it is the caller's and can still be changed, or returns
    /// <see langword="null"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The edit, or <see langword="null"/> when the checkout isn't the caller's, before or after the lock.</returns>
    Task<ICheckoutPaymentEdit> BeginOwnedEditAsync(string sessionId, Func<CancellationToken, Task<CheckoutSession>> findOwned, CancellationToken cancellationToken = default);
}
