using CrestApps.OrchardCore.Checkout.Core.Models;
using CrestApps.OrchardCore.Checkout.Core.Telemetry;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Transactions.Models;
using OrchardCore.Entities;

namespace CrestApps.OrchardCore.Checkout.Core.Services;

// The steps of beginning a payment and of completing a checkout, each with a name of its own.
public sealed partial class DefaultCheckoutEngine
{
    private const string DeclinedMessage = "The payment was declined. Please try again or choose another payment method.";

    // The provider refused an obligation. The attempts that were already created are left in place: they are durable
    // records of real remote resources and the reconciliation sweep resolves them. They are committed here, inside the
    // lock, so a retry that starts the instant this request returns sees them and resumes instead of creating a second set.
    private async Task<PaymentBeginOutcome> ProviderRefusedAsync(
        TelemetryScope telemetry,
        CheckoutSession session,
        ICheckoutPaymentProvider provider,
        BegunObligation begunObligation,
        BeginPaymentOptions options,
        CancellationToken cancellationToken)
    {
        var declined = begunObligation.Declined;

        // The server asked for the money and the provider may have taken it. There is no buyer to try again, so the checkout
        // waits for the provider from here on. (An agent's credential can be sent again, with the same idempotency key, so
        // its checkout stays open to it.)
        var waits = begunObligation.OutcomeUnknown && CheckoutPaymentDataKeys.IsSet(options.ProviderData, CheckoutPaymentDataKeys.OffSession);

        if (waits)
        {
            MarkPaymentPending(session);

            await _sessionStore.SaveAsync(session, cancellationToken);
        }

        await _session.SaveChangesAsync(cancellationToken);

        var failure = PaymentBeginOutcome.Failure(declined
            ? DeclinedMessage
            : begunObligation.BuyerMessage ?? (waits
                ? "The payment provider hasn't confirmed this payment yet. We'll keep checking, so please don't pay again."
                : "The payment could not be started. Please try again or choose another payment method."));

        failure.ProviderErrorMessage = begunObligation.ProviderError;
        failure.Declined = declined;
        failure.RequiresAuthentication = begunObligation.RequiresAuthentication;
        failure.CardBrand = begunObligation.CardBrand;
        failure.OutcomeUnknown = begunObligation.OutcomeUnknown;
        failure.FailureKind = begunObligation.FailureKind;

        var failureOutcome = begunObligation.RequiresAuthentication
            ? CheckoutTelemetry.PaymentBeginRequiresAuthentication
            : declined
                ? CheckoutTelemetry.PaymentBeginDeclined
                : CrestAppsOrchardCoreTelemetry.OutcomeError;

        telemetry.SetOutcome(failureOutcome);
        CheckoutTelemetry.RecordPaymentBegin(CheckoutTelemetry.GetProviderTag(provider), failureOutcome, declined ? null : "provider_error");

        return failure;
    }

    // A new attempt for an obligation, stored BEFORE the provider is contacted: a crash between the two must leave a
    // record that the reconciliation sweep can resolve, not an invisible charge.
    private async Task<PaymentAttempt> CreateStoredAttemptAsync(
        CheckoutSession session,
        CheckoutInvoice invoice,
        ICheckoutPaymentProvider provider,
        string obligationId,
        List<PaymentAttempt> existingAttempts,
        BeginPaymentOptions options,
        CancellationToken cancellationToken)
    {
        var attempt = CreateAttempt(session, invoice, provider.Key, obligationId, CheckoutPaymentDataKeys.IsSet(options?.ProviderData, CheckoutPaymentDataKeys.OffSession));
        attempt.CreatedUtc = _clock.UtcNow;

        // A caller that charges the same thing from more than one checkout gives its own key, so the provider sees
        // one charge whichever checkout gets there.
        if (!string.IsNullOrWhiteSpace(options?.IdempotencyKey))
        {
            attempt.IdempotencyKey = $"{options.IdempotencyKey.Trim()}_{obligationId}";
        }

        // A declined or set-aside attempt is over, so a new one for the same obligation is a new charge with its own
        // idempotency key: a declined one's key replays the decline, and a canceled one's names another attempt, which
        // Stripe refuses as the same key with other parameters.
        var endedBefore = CountEndedAttempts(existingAttempts, obligationId, provider.Key);

        if (endedBefore > 0)
        {
            attempt.IdempotencyKey += "_retry" + endedBefore;
        }

        await _attemptStore.CreateAsync(attempt, cancellationToken);

        return attempt;
    }

    // The gateway refused the money, so this attempt is over. Recording that, with the gateway's reason and reference,
    // keeps the ledger truthful and stops a later begin from resuming an attempt that can never settle. A card the payer
    // tried is counted for the card-testing protection; a saved card charged without them is not.
    private async Task RecordDeclinedAsync(
        CheckoutSession session,
        PaymentAttempt attempt,
        PaymentBeginResult result,
        BeginPaymentOptions options,
        CancellationToken cancellationToken)
    {
        var previousState = attempt.State;

        attempt.State = PaymentAttemptState.Failed;
        attempt.IsUnanswered = false;
        attempt.FailureReason = result.ErrorMessage;
        attempt.FailureKind = result.FailureKind;

        if (!string.IsNullOrEmpty(result.ProviderReference))
        {
            attempt.ProviderReference = result.ProviderReference;
        }

        await _attemptStore.UpdateAsync(attempt, cancellationToken);

        if (_declineRecorder is not null && PaymentDeclineRecorder.IsNewDecline(previousState, attempt.State) && !attempt.IsOffSession && !CheckoutPaymentDataKeys.IsSet(options.ProviderData, CheckoutPaymentDataKeys.OffSession))
        {
            await _declineRecorder.RecordAsync(session, attempt, cancellationToken);
        }
    }

    // The answer for a checkout that is missing or already finished, or null when it can still be completed.
    internal static CheckoutCompletionResult GetFinishedResult(CheckoutSession session)
    {
        if (session is null)
        {
            return new CheckoutCompletionResult { Status = CheckoutCompletionStatus.NotFound };
        }

        if (session.Status == CheckoutSessionStatus.Completed)
        {
            return new CheckoutCompletionResult { Status = CheckoutCompletionStatus.AlreadyCompleted };
        }

        if (IsTerminal(session.Status))
        {
            return new CheckoutCompletionResult
            {
                Status = session.Status == CheckoutSessionStatus.Canceled
                    ? CheckoutCompletionStatus.Canceled
                    : CheckoutCompletionStatus.Failed,
                ErrorMessage = session.TryGet<CheckoutFailure>(out var failure) ? failure.Reason : null,
            };
        }

        return null;
    }

    // The buyer's payment was declined before this check and nothing was paid. They were told then, and the checkout is still
    // theirs to pay: a check that comes before their next payment (a status poll, the sweep) must not end it. It goes back to
    // where a checkout waits for its buyer, so it expires with the others when they don't come back.
    private async Task<CheckoutCompletionResult> AskToPayAgainAsync(CheckoutSession session, CheckoutReconciliationResult reconciliation, CancellationToken cancellationToken)
    {
        // A checkout can take two payments. While one is on its way, nobody is asked to pay for the other: what becomes of the
        // checkout is known only once the first is settled or failed.
        if (reconciliation.HasPaymentUnderWay)
        {
            return await WaitForProviderAsync(session, reconciliation, cancellationToken);
        }

        if (session.Status != CheckoutSessionStatus.Pending)
        {
            // Its time is left as it is: the buyer did nothing, so it expires no later than it would have.
            session.Status = CheckoutSessionStatus.Pending;

            await _sessionStore.SaveAsync(session, cancellationToken);
        }

        await _session.SaveChangesAsync(cancellationToken);

        return new CheckoutCompletionResult
        {
            Status = CheckoutCompletionStatus.Blocked,
            BlockingStepKey = CheckoutConstants.PaymentStepKey,
            ErrorMessage = DeclinedMessage,
        };
    }

    // Not every obligation is settled yet.
    private async Task<CheckoutCompletionResult> WaitForProviderAsync(CheckoutSession session, CheckoutReconciliationResult reconciliation, CancellationToken cancellationToken)
    {
        var pending = new CheckoutCompletionResult { Status = CheckoutCompletionStatus.Pending };

        foreach (var obligationId in reconciliation.OutstandingObligationIds)
        {
            pending.OutstandingObligationIds.Add(obligationId);
        }

        // A checkout that was submitted without a payment ever being begun has nothing to wait for:
        // it is still the customer's to act on, so it stays where it is instead of moving to a state
        // that only a provider can move it out of.
        if (!reconciliation.HasAttempts)
        {
            return pending;
        }

        // The provider has not given an authoritative answer yet. Record that we are waiting and let
        // the caller poll; blocking a request here would tie up a worker per customer and still time
        // out behind a proxy long before a slow provider finished.
        MarkPaymentPending(session);

        await _sessionStore.SaveAsync(session, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);

        return pending;
    }
}
