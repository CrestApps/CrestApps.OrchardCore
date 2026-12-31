using CrestApps.OrchardCore.Checkout.Core.Models;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using OrchardCore.Locking.Distributed;

namespace CrestApps.OrchardCore.Checkout.Core.Services;

/// <summary>
/// The one rule that says whether the payment a hold stands for may still take the money, for the payment gates
/// (<see cref="CheckoutPaymentHoldService"/>) and for those who only ask (<see cref="ILiveCheckoutLookup"/>).
/// </summary>
public static class CheckoutPaymentHoldStates
{
    /// <summary>
    /// Returns what the payment of a hold may still do. It changes nothing.
    /// </summary>
    /// <param name="hold">The hold, which names its checkout.</param>
    /// <param name="status">The status of that checkout, or <see langword="null"/> when there is no such checkout.</param>
    /// <param name="attempts">The payment attempts.</param>
    /// <param name="distributedLock">The lock a checkout's begin holds while it talks to the provider.</param>
    /// <param name="utcNow">The time now.</param>
    /// <param name="isApplied">Whether the record already applied a succeeded attempt, which then holds nothing.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public static async Task<CheckoutPaymentHoldState> GetAsync(
        CheckoutPaymentHold hold,
        CheckoutSessionStatus? status,
        IPaymentAttemptStore attempts,
        IDistributedLock distributedLock,
        DateTime utcNow,
        Func<PaymentAttempt, bool> isApplied = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(hold);
        ArgumentNullException.ThrowIfNull(attempts);
        ArgumentNullException.ThrowIfNull(distributedLock);

        if (status is null or CheckoutSessionStatus.Completed or CheckoutSessionStatus.Failed or CheckoutSessionStatus.Canceled or CheckoutSessionStatus.Expired)
        {
            return CheckoutPaymentHoldState.Free;
        }

        // A begin still talking to the provider holds its checkout's lock, and the attempt it makes is committed only once
        // the provider answers. A retry after a decline has only failed attempts on record until then, so the lock is what
        // says a payment may be under way, however many attempts the holder has.
        if (await distributedLock.IsLockAcquiredAsync(CheckoutConstants.SessionLockPrefix + hold.SessionId))
        {
            return CheckoutPaymentHoldState.Held;
        }

        var made = (await attempts.GetBySessionAsync(hold.SessionId, cancellationToken)).ToList();

        // Let through the gate, its payment hasn't reached the provider yet, or didn't and never will.
        if (made.Count == 0)
        {
            return utcNow - hold.HeldUtc < CheckoutPaymentHold.BeginWindow ? CheckoutPaymentHoldState.Held : CheckoutPaymentHoldState.Free;
        }

        if (made.Any(attempt => attempt.State == PaymentAttemptState.Succeeded && isApplied?.Invoke(attempt) != true))
        {
            return CheckoutPaymentHoldState.Held;
        }

        return made.Any(attempt => attempt.State is PaymentAttemptState.Created or PaymentAttemptState.Pending)
            ? CheckoutPaymentHoldState.Unfinished
            : CheckoutPaymentHoldState.Free;
    }
}
