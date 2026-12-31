using CrestApps.OrchardCore.Checkout.Core.Telemetry;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Transactions.Models;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Checkout.Core.Services;

/// <summary>
/// Giving back what a checkout collected when it can't complete.
/// </summary>
public sealed partial class DefaultCheckoutEngine
{
    // The checkout grew after its payment was begun, and what was paid doesn't cover it any more: the payment is given back
    // and the checkout ends. A payment that was only promised took nothing, so nothing is said to be refunded.
    private async Task<CheckoutCompletionResult> UndoShortPaymentAsync(
        CheckoutSession session,
        CheckoutFlow flow,
        CheckoutInvoice invoice,
        (string ObligationId, decimal Paid, decimal Due, string ProviderKey, string TransactionId) shortfall,
        IEnumerable<string> settledObligationIds,
        CancellationToken cancellationToken)
    {
        var promised = IsDeferred(shortfall.ProviderKey);

        _logger.LogWarning(
            "Obligation '{ObligationId}' of checkout '{SessionId}' settled {Paid} {Currency} but the invoice now asks {Due}; the checkout is not completed and the payment is undone.",
            shortfall.ObligationId,
            session.SessionId,
            shortfall.Paid,
            invoice.Currency,
            shortfall.Due);

        await _paymentIssues.RecordAsync(new PaymentIssue
        {
            Kind = PaymentIssueKinds.PaymentShortOfInvoice,
            Message = promised
                ? "The checkout changed after the buyer promised to pay for it later and the promise no longer covered it, so the checkout was not completed. No money was taken."
                : "The checkout changed after its payment was begun and the payment no longer covered it, so the checkout was not completed and the payment was refunded.",
            ReferenceType = "CheckoutSession",
            ReferenceId = session.SessionId,
            ProviderKey = shortfall.ProviderKey,
            ProviderReference = shortfall.TransactionId,
            Amount = shortfall.Paid,
            Currency = invoice.Currency,
        }, cancellationToken);

        await CompensateAsync(session, settledObligationIds, cancellationToken);

        return await FailAsync(
            session,
            flow,
            promised
                ? "The checkout changed after it was placed, so it was not completed and nothing was charged. Please order again for the new total."
                : "The checkout changed after the payment was started, so the payment was refunded. Please pay again for the new total.",
            cancellationToken);
    }

    // Returns money already collected for a checkout that cannot complete. Without this a customer whose
    // second obligation was declined would keep paying for the first one forever.
    private async Task CompensateAsync(CheckoutSession session, IEnumerable<string> settledObligationIds, CancellationToken cancellationToken)
    {
        var settled = settledObligationIds.ToHashSet(StringComparer.Ordinal);

        if (settled.Count == 0)
        {
            return;
        }

        var attempts = await _attemptStore.GetBySessionAsync(session.SessionId, cancellationToken);

        foreach (var attempt in attempts)
        {
            if (attempt.State != PaymentAttemptState.Succeeded ||
                string.IsNullOrEmpty(attempt.TransactionId) ||
                !settled.Contains(attempt.ObligationId))
            {
                continue;
            }

            // A promise to pay later (Pay Later, a bank transfer, cash on delivery) moved no money, so there is none to give
            // back. A refund of it would wait for an operator to return what nobody paid.
            if (IsDeferred(attempt.ProviderKey))
            {
                continue;
            }

            try
            {
                // Refunds go through the durable refund service, never straight to the gateway, so the
                // refund is recorded before it is issued and the gateway's own refund notification
                // correlates to it instead of being quarantined for manual review.
                var refund = await _refundService.RequestRefundAsync(
                    new RequestPaymentRefundContext
                    {
                        SessionId = session.SessionId,
                        OriginalTransactionId = attempt.TransactionId,
                        Reason = "The checkout could not be completed, so the settled obligations were returned.",
                    },
                    cancellationToken);

                if (refund?.Status is RefundStatus.Failed or RefundStatus.Canceled)
                {
                    _logger.LogError("The refund '{RefundId}' of settled obligation '{ObligationId}' of checkout '{SessionId}' ended as {Status}: {Reason}. This payment must be refunded manually.", refund.ItemId, attempt.ObligationId, session.SessionId, refund.Status, refund.FailureReason);

                    await RecordRefundFailedAsync(session, attempt, refund.FailureReason, cancellationToken);

                    continue;
                }

                // One the provider has yet to finish, or an operator to make, is listed with the refunds until it is.
                CheckoutTelemetry.RecordCompensation(
                    attempt.ProviderKey,
                    refund?.Status == RefundStatus.Succeeded ? CheckoutTelemetry.CompensationRefunded : CheckoutTelemetry.CompensationPending);
            }
            catch (Exception exception)
            {
                // The customer's money is at stake, so a failure here is loud: an operator has to resolve it, so it is
                // listed as a payment issue as well as logged.
                _logger.LogError(exception, "Failed to compensate settled obligation '{ObligationId}' of checkout '{SessionId}'. This payment must be refunded manually.", attempt.ObligationId, session.SessionId);

                await RecordRefundFailedAsync(session, attempt, exception.Message, cancellationToken);
            }
        }
    }

    private async Task RecordRefundFailedAsync(CheckoutSession session, PaymentAttempt attempt, string error, CancellationToken cancellationToken)
    {
        CheckoutTelemetry.RecordCompensation(attempt.ProviderKey, CheckoutTelemetry.CompensationFailed);

        var recorded = await _paymentIssues.RecordAsync(new PaymentIssue
        {
            Kind = PaymentIssueKinds.RefundFailed,
            Message = "Refund this payment in the payment provider's dashboard: the checkout could not be completed and the automatic refund failed.",
            Error = error,
            ReferenceType = "CheckoutSession",
            ReferenceId = session.SessionId,
            ProviderKey = attempt.ProviderKey,
            ProviderReference = attempt.TransactionId,

            // What the buyer paid, tax included: staff give back what the issue says.
            Amount = attempt.ConfirmedAmount > 0m ? attempt.ConfirmedAmount + attempt.ConfirmedTaxAmount : attempt.ExpectedAmount + attempt.ExpectedTaxAmount,
            Currency = attempt.Currency,
        }, cancellationToken);

        if (recorded)
        {
            await MarkRefundFailedAsync(attempt, cancellationToken);
        }
    }

    // Whoever cancels this checkout later doesn't list the same payment again. It is read again first: a refund commits, and the
    // session then forgets the copy at hand. Without the mark the payment can be listed twice, which is no reason to leave the
    // other payments of the checkout with the store.
    private async Task MarkRefundFailedAsync(PaymentAttempt attempt, CancellationToken cancellationToken)
    {
        try
        {
            if (await _attemptStore.ReloadAsync(attempt.ItemId, cancellationToken) is { } stored)
            {
                stored.ReportedIssues = [.. stored.ReportedIssues ?? [], PaymentIssueKinds.RefundFailed];

                await _attemptStore.UpdateAsync(stored, cancellationToken);
            }
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Payment attempt '{AttemptId}' couldn't be marked as listed for a refund, so it may be listed again.", attempt.ItemId);
        }
    }

    // Whether the provider only records a promise to pay later, so its "succeeded" payment moved no money.
    private bool IsDeferred(string providerKey)
        => _providerResolver.GetProvider(providerKey)?.Capabilities?.DefersPayment == true;
}
