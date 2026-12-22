using CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;
using CrestApps.OrchardCore.PaymentAuthorizations.Services;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Core.FollowUps;

/// <summary>
/// Tells one observer of one change.
/// </summary>
public sealed class PaymentAuthorizationWorkHandler : ILeasedWorkHandler<PaymentAuthorizationWork>
{
    // An observer whose feature is off is kept for a while, in case the feature comes back.
    private static readonly TimeSpan _keepMissingObserver = TimeSpan.FromDays(30);

    private readonly PaymentAuthorizationStore _store;
    private readonly IEnumerable<IPaymentAuthorizationObserver> _observers;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="PaymentAuthorizationWorkHandler"/> class.
    /// </summary>
    /// <param name="store">The authorizations.</param>
    /// <param name="observers">The observers.</param>
    /// <param name="clock">The clock.</param>
    public PaymentAuthorizationWorkHandler(
        PaymentAuthorizationStore store,
        IEnumerable<IPaymentAuthorizationObserver> observers,
        IClock clock)
    {
        _store = store;
        _observers = observers;
        _clock = clock;
    }

    /// <inheritdoc/>
    public async Task<LeasedWorkOutcome> HandleAsync(PaymentAuthorizationWork work, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(work);

        var authorization = await _store.FindFreshAsync(work.AuthorizationId, cancellationToken);

        if (authorization is null)
        {
            // Deleted since, once its time to be kept was over: there is nothing left to tell.
            return LeasedWorkOutcome.Done;
        }

        var observer = _observers.FirstOrDefault(candidate => string.Equals(candidate.GetType().FullName, work.Observer, StringComparison.Ordinal));

        if (observer is null)
        {
            var reason = $"The observer '{work.Observer}' isn't available. Its feature may be off.";

            return _clock.UtcNow - work.CreatedUtc > _keepMissingObserver
                ? LeasedWorkOutcome.GiveUp(reason)
                : LeasedWorkOutcome.Wait(reason);
        }

        await (work.Event switch
        {
            PaymentAuthorizationEvent.Granted => observer.GrantedAsync(authorization, cancellationToken),
            PaymentAuthorizationEvent.Revoked => observer.RevokedAsync(authorization, cancellationToken),
            PaymentAuthorizationEvent.Expired => observer.ExpiredAsync(authorization, cancellationToken),
            _ => Task.CompletedTask,
        });

        return LeasedWorkOutcome.Done;
    }
}
