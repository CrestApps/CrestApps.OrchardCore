using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.BankDebits.Services;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Services;

namespace CrestApps.OrchardCore.Checkout.BankDebits.Services;

/// <summary>
/// Tells Checkout that a debit cleared, failed or was returned. It reports where the debit stands now and not what changed,
/// so changes that arrive late, twice or out of order end in the same state.
/// </summary>
internal sealed class BankDebitPaymentObserver : IBankDebitObserver
{
    private readonly IPaymentAttemptStore _attempts;
    private readonly IPaymentResolutionService _resolution;
    private readonly BankDebitRefunds _refunds;

    /// <summary>
    /// Initializes a new instance of the <see cref="BankDebitPaymentObserver"/> class.
    /// </summary>
    /// <param name="attempts">Finds the payment the debit is of.</param>
    /// <param name="resolution">Records what became of the payment.</param>
    /// <param name="refunds">Stops refunds of a debit the bank took back.</param>
    public BankDebitPaymentObserver(
        IPaymentAttemptStore attempts,
        IPaymentResolutionService resolution,
        BankDebitRefunds refunds)
    {
        _attempts = attempts;
        _resolution = resolution;
        _refunds = refunds;
    }

    /// <inheritdoc />
    public async Task OnChangedAsync(BankDebitChange change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        var debit = change.Debit;

        if (debit.Source.Kind != TransactionsConstants.RecordKind ||
            debit.Status is not (BankDebitStatus.Cleared or BankDebitStatus.Returned or BankDebitStatus.Canceled) ||
            await _attempts.GetByIdempotencyKeyAsync(debit.IdempotencyKey, cancellationToken) is not { } attempt ||
            !string.Equals(attempt.ProviderKey, CheckoutBankDebitsConstants.ProviderKey, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var payment = new PaymentResolutionContext
        {
            PaymentAttemptId = attempt.ItemId,
            ProviderKey = CheckoutBankDebitsConstants.ProviderKey,
            ProviderReference = debit.ItemId,
        };
        var tookMoneyBack = debit.Status == BankDebitStatus.Returned && debit.ClearedUtc is not null;

        if (debit.Status == BankDebitStatus.Cleared)
        {
            payment.OccurredUtc = debit.ClearedUtc;
        }
        else
        {
            payment.FailureKind = BankDebitPayments.KindOf(debit.Failure);
            payment.ReasonCode = debit.ReturnCode;
            payment.Reason = debit.FailureReason;
            payment.OccurredUtc = debit.EndedUtc;
        }

        // Before the payment is reversed, so money the bank already took back is not sent to the payer as well.
        var sentRefunds = tookMoneyBack ? await _refunds.StopAsync(debit, cancellationToken) : [];

        var result = debit.Status == BankDebitStatus.Cleared
            ? await _resolution.ClearedAsync(payment, cancellationToken)
            : tookMoneyBack
                ? await _resolution.ReturnedAsync(payment, cancellationToken)
                : await _resolution.FailedAsync(payment, cancellationToken);

        if (!result.IsHandled)
        {
            // Reported again later: the payment is being changed by someone else, or can't be found yet.
            throw new InvalidOperationException($"The bank debit '{debit.ItemId}' could not be reported to the payment '{attempt.ItemId}': {result.Status}.");
        }

        if (sentRefunds.Count > 0)
        {
            await _refunds.ReportSentAsync(debit, sentRefunds, cancellationToken);
        }
    }
}
