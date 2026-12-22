using CrestApps.OrchardCore.PaymentAuthorizations.Models;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Services;

/// <summary>
/// Hears of the changes of payment authorizations. Register one with <c>AddPaymentAuthorizationObserver</c>.
/// </summary>
/// <remarks>
/// Each observer is told after the change is saved, in a scope of its own that is saved when it returns. One that throws
/// is told again later, and so is one whose answer was lost, so an observer must be safe to run twice. An observer can be
/// told of a grant after the authorization was revoked: read <see cref="PaymentAuthorization.Status"/> before acting on
/// it, and never take the call itself as permission to charge.
/// </remarks>
public interface IPaymentAuthorizationObserver
{
    /// <summary>
    /// Runs after the payer signed.
    /// </summary>
    /// <param name="authorization">The authorization as it is now.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task that ends when the observer is done.</returns>
    Task GrantedAsync(PaymentAuthorization authorization, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Runs after a granted authorization was revoked. Stop every charge planned on it.
    /// </summary>
    /// <param name="authorization">The authorization as it is now.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task that ends when the observer is done.</returns>
    Task RevokedAsync(PaymentAuthorization authorization, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Runs after a granted authorization passed its last day.
    /// </summary>
    /// <param name="authorization">The authorization as it is now.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task that ends when the observer is done.</returns>
    Task ExpiredAsync(PaymentAuthorization authorization, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
