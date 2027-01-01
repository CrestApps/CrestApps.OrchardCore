namespace CrestApps.OrchardCore.Checkout.Services;

/// <summary>
/// An edit of a checkout in progress, from <see cref="ICheckoutPaymentReleaseService.BeginEditAsync"/>. It holds the
/// checkout's lock, the one the checkout engine takes to begin a payment, from before the live payments are set aside
/// until the edit is committed: a payment begun between the release and the save would be for the old total.
/// </summary>
public interface ICheckoutPaymentEdit : IAsyncDisposable
{
    /// <summary>
    /// Gets whether the edit may go ahead. <see cref="CheckoutPaymentReleaseResult.PaymentInProgress"/> when the lock
    /// could not be taken (a payment is being begun right now), or a live payment could not be set aside.
    /// </summary>
    CheckoutPaymentReleaseResult Result { get; }

    /// <summary>
    /// Gets the checkout as read under the lock, for an edit started by
    /// <see cref="ICheckoutPaymentReleaseService.BeginOwnedEditAsync"/>; otherwise <see langword="null"/>.
    /// </summary>
    CheckoutSession Session { get; }

    /// <summary>
    /// Cancels and supersedes every live payment of the checkout at its provider, under the lock the edit holds. What was
    /// set aside is committed with <see cref="CommitAsync"/>. When a payment stands (the provider took it, or won't cancel
    /// it), the edit is over: what was set aside before it is committed, the lock is let go, and the edit must not be
    /// applied.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether the edit may go ahead; also kept in <see cref="Result"/>.</returns>
    Task<CheckoutPaymentReleaseResult> ReleaseAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Commits what <see cref="ReleaseAsync"/> set aside, before the edit is saved, and keeps the lock: an edit that fails is
    /// rolled back, and would take with it the only record that the payment was canceled at its provider.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token. It doesn't stop the commit of a payment that was set aside,
    /// which stays canceled at its provider when the request ends.</param>
    /// <returns><see langword="true"/> when a payment was set aside and that was committed. The store then forgot what it
    /// had loaded, so read the checkout after it, unless the edit is made on it already. <see langword="false"/> when there
    /// was nothing to commit.</returns>
    Task<bool> SaveReleaseAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Commits the edit and lets go of the checkout's lock, so the next payment begun is for the new total. Disposing
    /// without committing lets go of the lock and leaves the edit to the end of the request.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task CommitAsync(CancellationToken cancellationToken = default);
}
