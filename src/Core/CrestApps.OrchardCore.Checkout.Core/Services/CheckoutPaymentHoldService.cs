using CrestApps.OrchardCore.Checkout.Core.Models;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Checkout.Core.Services;

/// <inheritdoc/>
public sealed class CheckoutPaymentHoldService : ICheckoutPaymentHoldService
{
    private readonly IPaymentAttemptStore _attempts;
    private readonly ICheckoutSessionStore _sessions;
    private readonly ICheckoutPaymentReleaseService _release;
    private readonly IDistributedLock _distributedLock;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="CheckoutPaymentHoldService"/> class.
    /// </summary>
    /// <param name="attempts">The payment attempts, which tell whether the holder's payment may still take the money.</param>
    /// <param name="sessions">The checkout sessions, which tell whether the holder's checkout is finished.</param>
    /// <param name="release">Cancels the holder's payment once it held the record too long and took nothing.</param>
    /// <param name="distributedLock">The lock a checkout's begin holds while it talks to the provider.</param>
    /// <param name="clock">The clock.</param>
    public CheckoutPaymentHoldService(
        IPaymentAttemptStore attempts,
        ICheckoutSessionStore sessions,
        ICheckoutPaymentReleaseService release,
        IDistributedLock distributedLock,
        IClock clock)
    {
        _attempts = attempts;
        _sessions = sessions;
        _release = release;
        _distributedLock = distributedLock;
        _clock = clock;
    }

    /// <inheritdoc/>
    public async Task<bool> IsHeldByAnotherAsync(CheckoutPaymentHold hold, string sessionId, Func<PaymentAttempt, bool> isApplied = null, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(hold?.SessionId) ||
            string.Equals(hold.SessionId, sessionId, StringComparison.Ordinal))
        {
            return false;
        }

        var holder = await _sessions.GetAsync(hold.SessionId, cancellationToken);
        var state = await CheckoutPaymentHoldStates.GetAsync(hold, holder?.Status, _attempts, _distributedLock, _clock.UtcNow, isApplied, cancellationToken);

        // A payment begun and not finished holds the record for a while; after that it is canceled at the provider,
        // which refuses when the money was taken or is being taken, and the record is free again.
        return state switch
        {
            CheckoutPaymentHoldState.Free => false,
            CheckoutPaymentHoldState.Unfinished => _clock.UtcNow - hold.HeldUtc < CheckoutPaymentHold.PendingHoldLimit ||
                await _release.ReleaseAsync(hold.SessionId, cancellationToken) != CheckoutPaymentReleaseResult.Released,
            _ => true,
        };
    }

    /// <inheritdoc/>
    public CheckoutPaymentHold Take(CheckoutPaymentHold current, string sessionId)
        => new()
        {
            SessionId = sessionId,
            HeldUtc = current is not null && string.Equals(current.SessionId, sessionId, StringComparison.Ordinal)
                ? current.HeldUtc
                : _clock.UtcNow,
        };
}
