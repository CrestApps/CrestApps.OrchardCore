using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Customers.Services;
using CrestApps.OrchardCore.Transactions.Models;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Transactions.Services;

/// <summary>
/// Closing the checkout a transaction could still be paid through before a saved payment method is charged for it.
/// </summary>
public sealed partial class DefaultTransactionCommandService
{
    private const string ReplacedByChargeReason = "Replaced by a charge of a saved payment method.";

    // A checkout nobody paid yet is canceled, so it can't be paid later by accident. One the payer paid, or is paying, is left to
    // complete. Their payment is put on the balance when it does, which can be after this, so nothing is charged now: the next
    // try applies it before it charges what is left. Returns null when the balance can be charged.
    private async Task<TransactionCommandResult> CloseUnpaidCheckoutAsync(
        TransactionCommandResult result,
        string transactionId,
        ICheckoutEngine checkoutEngine,
        ICheckoutSessionStore sessionStore,
        ISavedPaymentMethodStore paymentMethods,
        CancellationToken cancellationToken)
    {
        var previous = await sessionStore.GetByReferenceAsync(TransactionsConstants.ReferenceTypes.Transaction, transactionId, cancellationToken: cancellationToken);

        if (previous?.Status != CheckoutSessionStatus.Pending)
        {
            return null;
        }

        var closed = await checkoutEngine.CancelUnlessPaidAsync(previous.SessionId, ReplacedByChargeReason, cancellationToken);
        var payments = closed?.Status == CheckoutCompletionStatus.Pending ? await GetPaymentsAsync(previous.SessionId, cancellationToken) : [];

        if (payments.Length > 0 && !payments.Any(payment => payment.IsInFlight()))
        {
            // A payment the payer only opened can't be closed just then. Nothing is on its way, so the charge waits for that
            // payment by name, which is what reports one that waits too long.
            if (payments.FirstOrDefault(payment => payment.IsOpen()) is { } opened)
            {
                result.BlockingAttempt = opened;
                result.ChargeStatus = SavedPaymentMethodChargeStatus.Failed;

                return result.Fail(S["A payment the payer opened for this balance couldn't be closed at the payment provider, so nothing was charged. Try again later."]);
            }

            // Everything paid on it was on the balance before this. Nothing else moves such a checkout on, so waiting for it would
            // keep the rest from ever being charged.
            if (IsAllOnTheBalance(result.Transaction, payments))
            {
                closed = await checkoutEngine.CancelAsync(previous.SessionId, ReplacedByChargeReason, cancellationToken);
            }
        }

        if (closed is not { Status: CheckoutCompletionStatus.Pending or CheckoutCompletionStatus.AlreadyCompleted } &&
            !await HasOpenAttemptAsync(_serviceProvider, previous.SessionId, cancellationToken))
        {
            return null;
        }

        result.IsEarlierPayment = true;

        await ReadFreshAsync(transactionId, cancellationToken);

        return await ChargedAsync(result, transactionId, completed: false, chargedId: null, paymentMethods, cancellationToken);
    }

    private async Task<PaymentAttempt[]> GetPaymentsAsync(string sessionId, CancellationToken cancellationToken)
        => _serviceProvider.GetService<IPaymentAttemptStore>() is { } attemptStore
            ? [.. await attemptStore.GetBySessionAsync(sessionId, cancellationToken) ?? []]
            : [];

    // Whether the payments that succeeded, one at least, are all recorded on the transaction as it was read for this charge. One
    // that succeeded since isn't: the payer's own request is still putting it there.
    private static bool IsAllOnTheBalance(Transaction transaction, PaymentAttempt[] payments)
    {
        var succeeded = payments.Where(payment => payment.State == PaymentAttemptState.Succeeded).ToArray();

        return succeeded.Length > 0 && succeeded.All(payment => transaction.Events.Any(recorded =>
            recorded.Type == TransactionEventType.PaymentRecorded &&
            string.Equals(recorded.PaymentAttemptId, payment.ItemId, StringComparison.Ordinal)));
    }
}
