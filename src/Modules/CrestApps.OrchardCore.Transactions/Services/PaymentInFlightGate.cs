using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Transactions.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Locking.Distributed;

namespace CrestApps.OrchardCore.Transactions.Services;

/// <summary>
/// Refuses to begin a payment of a transaction while another one is in flight for it: the scheduled charge the bank is
/// still settling, or one the provider never answered. The customer who opened the pay link before that charge was made is
/// told to wait instead of paying twice.
/// </summary>
public sealed class PaymentInFlightGate : ICheckoutPaymentGate
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromSeconds(30);

    private readonly IPaymentsInFlight _paymentsInFlight;
    private readonly TransactionsBeingCharged _beingCharged;
    private readonly IDistributedLock _distributedLock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PaymentInFlightGate"/> class.
    /// </summary>
    /// <param name="paymentsInFlight">Finds the payment in flight for a transaction.</param>
    /// <param name="beingCharged">The transactions this scope is charging itself.</param>
    /// <param name="distributedLock">The lock a charge of a saved payment method is made under.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public PaymentInFlightGate(
        IPaymentsInFlight paymentsInFlight,
        TransactionsBeingCharged beingCharged,
        IDistributedLock distributedLock,
        IStringLocalizer<PaymentInFlightGate> stringLocalizer)
    {
        _paymentsInFlight = paymentsInFlight;
        _beingCharged = beingCharged;
        _distributedLock = distributedLock;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task BeginningAsync(CheckoutPaymentBeginningContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Flow.Session is not CheckoutSession session || !string.Equals(session.ReferenceType, TransactionsConstants.ReferenceTypes.Transaction, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        IEnumerable<string> transactionIds = session.References.Count > 0
            ? session.References.Select(reference => reference.ReferenceId)
            : [session.ReferenceId];

        foreach (var transactionId in transactionIds.Where(id => !string.IsNullOrEmpty(id) && !_beingCharged.Contains(id)))
        {
            // Under the charge's own lock, held only for the look: a charge starting right now is either seen here, or
            // sees this checkout and closes it before it charges.
            var (locker, locked) = await _distributedLock.TryAcquireLockAsync(DefaultTransactionCommandService.ChargeLockPrefix + transactionId, _lockTimeout, _lockExpiration);

            if (!locked)
            {
                context.Refuse(S["This balance is being charged right now. Please check it again in a moment before paying."]);

                return;
            }

            await using var _ = locker;

            // The checkout's own payment is not another one: coming back to it resumes it.
            if (await _paymentsInFlight.FindAsync(transactionId, cancellationToken) is { } attempt &&
                !string.Equals(attempt.SessionId, session.SessionId, StringComparison.Ordinal))
            {
                context.Refuse(S["A payment for this balance is still being processed. You don't need to pay again. If it doesn't go through, you'll be asked to pay."]);

                return;
            }
        }
    }
}
