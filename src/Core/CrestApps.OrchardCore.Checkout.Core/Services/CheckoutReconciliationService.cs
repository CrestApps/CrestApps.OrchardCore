using CrestApps.OrchardCore.Checkout.Core.Telemetry;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Payments;
using Microsoft.Extensions.Logging;
using OrchardCore.Entities;
using OrchardCore.Modules;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;

namespace CrestApps.OrchardCore.Checkout.Core.Services;

/// <summary>
/// The default <see cref="ICheckoutReconciliationService"/>. It verifies every non-terminal durable
/// attempt against the owning provider's authoritative API, only settles an obligation when the provider
/// confirms it <em>and</em> the confirmed money matches what the attempt expected, and rebuilds the
/// session's payment metadata as a pure projection of the durable ledger. This is what guarantees the
/// checkout never shows an obligation as paid when the gateway actually failed, never accepts an
/// underpayment as settlement, and never loses a real charge because a cache entry expired.
/// </summary>
public sealed class CheckoutReconciliationService : ICheckoutReconciliationService
{
    private readonly IPaymentAttemptStore _attemptStore;
    private readonly ICheckoutPaymentProviderResolver _providerResolver;
    private readonly IClock _clock;
    private readonly ILogger<CheckoutReconciliationService> _logger;
    private readonly IPaymentDeclineRecorder _declineRecorder;

    /// <summary>
    /// Initializes a new instance of the <see cref="CheckoutReconciliationService"/> class.
    /// </summary>
    public CheckoutReconciliationService(
        IPaymentAttemptStore attemptStore,
        ICheckoutPaymentProviderResolver providerResolver,
        IClock clock,
        ILogger<CheckoutReconciliationService> logger,
        IPaymentDeclineRecorder declineRecorder = null)
    {
        _declineRecorder = declineRecorder;
        _attemptStore = attemptStore;
        _providerResolver = providerResolver;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<CheckoutReconciliationResult> ReconcileAsync(
        CheckoutSession session,
        IEnumerable<string> expectedObligationIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(expectedObligationIds);

        var result = new CheckoutReconciliationResult();

        // An attempt set aside because the total changed before it was paid was never charged, and a new one stands
        // for its obligation, if the invoice still has one.
        var attempts = (await _attemptStore.GetBySessionAsync(session.SessionId, cancellationToken)).Where(attempt => !attempt.IsSuperseded).ToList();

        // The payments the buyer made that were declined before this check, so nobody has to hear of them again.
        var declinedEarlier = attempts
            .Where(attempt => attempt.State == PaymentAttemptState.Failed && !attempt.IsOffSession)
            .ToHashSet();

        foreach (var attempt in attempts)
        {
            if (attempt.State is PaymentAttemptState.Succeeded
                or PaymentAttemptState.Failed
                or PaymentAttemptState.Canceled
                or PaymentAttemptState.Returned)
            {
                continue;
            }

            var provider = _providerResolver.GetProvider(attempt.ProviderKey);

            if (provider == null)
            {
                CheckoutTelemetry.RecordReconcileAttempt(CrestAppsOrchardCoreTelemetry.Unknown, CheckoutTelemetry.ReconcileNoProvider);
                _logger.LogWarning("No checkout payment provider registered for key '{ProviderKey}'; attempt '{AttemptId}' cannot be verified and its obligation stays outstanding.", attempt.ProviderKey, attempt.ItemId);

                result.HasPaymentUnderWay |= MayBeOnItsWay(attempt, awaitsPayer: false);

                continue;
            }

            var providerTag = CheckoutTelemetry.GetProviderTag(provider);
            var knownReference = attempt.ProviderReference;
            PaymentVerificationResult verification;

            try
            {
                verification = await provider.VerifyAsync(
                    new VerifyPaymentContext
                    {
                        Session = session,
                        Attempt = attempt,
                    },
                    cancellationToken);
            }
            catch (Exception exception)
            {
                CheckoutTelemetry.RecordReconcileAttempt(providerTag, CrestAppsOrchardCoreTelemetry.GetOutcome(exception));

                throw;
            }

            CheckoutTelemetry.RecordReconcileAttempt(providerTag, await ApplyVerificationAsync(session, attempt, verification, cancellationToken));

            result.HasPaymentUnderWay |= MayBeOnItsWay(attempt, verification.AwaitsPayer);

            // A provider that had to look the payment up names it on the attempt. What it found is kept whatever the outcome.
            if (!string.Equals(knownReference, attempt.ProviderReference, StringComparison.Ordinal))
            {
                await _attemptStore.UpdateAsync(attempt, cancellationToken);
            }
        }

        RebuildPaymentsMetadata(session, attempts);

        var settled = new HashSet<string>(StringComparer.Ordinal);
        var failed = new HashSet<string>(StringComparer.Ordinal);
        var open = new HashSet<string>(StringComparer.Ordinal);

        // An obligation is only settled by an attempt that is both succeeded and carries a provider
        // transaction id. This keeps obligation evaluation in lock-step with the payment-metadata
        // projection below, so an inconsistent "succeeded but no transaction id" record can never complete
        // a checkout while contributing no payment record.
        foreach (var attempt in attempts)
        {
            if (attempt.State == PaymentAttemptState.Succeeded && !string.IsNullOrEmpty(attempt.TransactionId))
            {
                settled.Add(attempt.ObligationId);
            }
            else if (attempt.State is PaymentAttemptState.Failed or PaymentAttemptState.Canceled or PaymentAttemptState.Returned)
            {
                failed.Add(attempt.ObligationId);
            }
            else if (attempt.State is PaymentAttemptState.Created or PaymentAttemptState.Pending)
            {
                open.Add(attempt.ObligationId);
            }
        }

        // An attempt that ended (a declined card, a payment canceled after too many declined cards) doesn't fail an
        // obligation the buyer is paying again with a newer attempt that can still succeed at the provider.
        failed.ExceptWith(open);

        // Evaluate the union of the caller's expected obligations and every obligation that actually has a
        // durable attempt, so a charge that exists but was omitted from the expected set can never be
        // silently dropped and reported as fully settled. A payment that ended without taking anything is no such charge: when
        // the invoice doesn't ask for its obligation any more, such as after a gift card paid everything, nobody owes it.
        var universe = new HashSet<string>(expectedObligationIds.Where(id => !string.IsNullOrEmpty(id)), StringComparer.Ordinal);
        var standing = attempts.Where(attempt => attempt.State is not (PaymentAttemptState.Failed or PaymentAttemptState.Canceled)).ToList();
        universe.UnionWith(standing
            .Select(attempt => attempt.ObligationId)
            .Where(id => !string.IsNullOrEmpty(id)));

        foreach (var obligationId in universe)
        {
            if (settled.Contains(obligationId))
            {
                result.SettledObligationIds.Add(obligationId);
            }
            else if (failed.Contains(obligationId))
            {
                result.FailedObligationIds.Add(obligationId);
            }
            else
            {
                result.OutstandingObligationIds.Add(obligationId);
            }
        }

        result.IsFullySettled = result.OutstandingObligationIds.Count == 0 && result.FailedObligationIds.Count == 0;
        result.HasAttempts = standing.Count > 0;
        result.HasOnlyEarlierDeclines = result.FailedObligationIds.Count > 0 &&
            attempts.Where(attempt => result.FailedObligationIds.Contains(attempt.ObligationId)).All(declinedEarlier.Contains);

        return result;
    }

    // A payment that isn't settled yet is taken for being on its way, unless it holds nothing at its provider or the provider
    // says that it only waits for the payer.
    private static bool MayBeOnItsWay(PaymentAttempt attempt, bool awaitsPayer)
        => attempt.IsInFlight() || (attempt.IsOpen() && DefaultCheckoutEngine.ReachedProvider(attempt) && !awaitsPayer);

    // Applies what the provider said to the attempt, and returns the reconciliation result for the telemetry.
    private async Task<string> ApplyVerificationAsync(
        CheckoutSession session,
        PaymentAttempt attempt,
        PaymentVerificationResult verification,
        CancellationToken cancellationToken)
    {
        switch (verification.Status)
        {
            case PaymentStatus.Succeeded:
                if (!TryValidateSettlement(attempt, verification, out var rejection))
                {
                    // The provider claims success but the money does not match what we expected. Never mark
                    // this obligation as paid on a discrepancy; keep the attempt non-terminal, record the
                    // reason for audit, and leave the obligation outstanding for manual reconciliation.
                    if (!string.Equals(attempt.FailureReason, rejection, StringComparison.Ordinal))
                    {
                        attempt.FailureReason = rejection;
                        await _attemptStore.UpdateAsync(attempt, cancellationToken);
                    }

                    _logger.LogError("Provider '{ProviderKey}' reported attempt '{AttemptId}' as succeeded but the confirmation was rejected: {Reason}. The obligation stays outstanding.", attempt.ProviderKey, attempt.ItemId, rejection);

                    return CheckoutTelemetry.ReconcileRejected;
                }

                attempt.State = PaymentAttemptState.Succeeded;
                attempt.TransactionId = verification.TransactionId;
                attempt.GatewayMode = verification.GatewayMode;
                attempt.ConfirmedAmount = verification.ReportsAuthoritativeAmount ? verification.Amount : attempt.ExpectedAmount;
                attempt.ConfirmedTaxAmount = verification.ReportsAuthoritativeAmount ? verification.TaxAmount : attempt.ExpectedTaxAmount;
                attempt.TaxSnapshot = verification.TaxSnapshot ?? attempt.TaxSnapshot;
                attempt.RiskLevel = verification.RiskLevel ?? attempt.RiskLevel;
                attempt.RiskScore = verification.RiskScore ?? attempt.RiskScore;
                attempt.FailureReason = null;
                attempt.FailureKind = null;
                attempt.IsUnanswered = false;
                attempt.SettlingUtc = null;
                await _attemptStore.UpdateAsync(attempt, cancellationToken);

                return CheckoutTelemetry.ReconcileSettled;

            case PaymentStatus.Failed:
                var previousState = attempt.State;
                var wasSettling = attempt.SettlingUtc.HasValue;

                attempt.State = PaymentAttemptState.Failed;

                // The payer is told why. What an unanswered charge has is the error of the connection, which isn't why it failed.
                attempt.FailureReason = verification.FailureReason ?? (attempt.IsUnanswered ? null : attempt.FailureReason);
                attempt.FailureKind = verification.FailureKind;
                attempt.IsUnanswered = false;
                attempt.SettlingUtc = null;
                await _attemptStore.UpdateAsync(attempt, cancellationToken);

                // Only non-terminal attempts are verified, so this is the attempt's one transition to failed. A charge the
                // server made without the payer present has no card tester behind it, and neither does a payment the bank
                // returned after days of settling, or one that ended without a card being declined, so they count nothing.
                if (_declineRecorder is not null && !verification.EndedWithoutDecline && !attempt.IsOffSession && !wasSettling && PaymentDeclineRecorder.IsNewDecline(previousState, attempt.State))
                {
                    await _declineRecorder.RecordAsync(session, attempt, cancellationToken);
                }

                return CheckoutTelemetry.ReconcileFailed;

            case PaymentStatus.Processing:
                // Accepted, and settling for days perhaps. Saved once, when it starts, so a payment checked every few
                // minutes isn't written every few minutes.
                if (attempt.SettlingUtc is null || attempt.IsUnanswered || attempt.State != PaymentAttemptState.Pending)
                {
                    attempt.State = PaymentAttemptState.Pending;
                    attempt.IsUnanswered = false;
                    attempt.SettlingUtc ??= _clock.UtcNow;
                    attempt.FailureReason = null;
                    await _attemptStore.UpdateAsync(attempt, cancellationToken);
                }

                return CheckoutTelemetry.ReconcileStillPending;

            default:
                // The provider does not yet have an authoritative answer; leave the attempt pending so a
                // later reconciliation (or webhook) can settle it. The obligation stays outstanding.
                return CheckoutTelemetry.ReconcileStillPending;
        }
    }

    private static bool TryValidateSettlement(PaymentAttempt attempt, PaymentVerificationResult verification, out string rejection)
    {
        if (string.IsNullOrEmpty(verification.TransactionId))
        {
            rejection = "the provider returned no transaction id";

            return false;
        }

        if (!verification.ReportsAuthoritativeAmount)
        {
            // A deferred provider (for example Pay Later) never moves money at a processor, so there is no
            // authoritative charged amount to cross-check. The transaction id is enough to record it.
            rejection = null;

            return true;
        }

        if (!string.Equals(verification.Currency, attempt.Currency, StringComparison.OrdinalIgnoreCase))
        {
            rejection = $"the provider charged in '{verification.Currency}' but the attempt expected '{attempt.Currency}'";

            return false;
        }

        var chargedBase = Money.ToMinorUnits(verification.Amount, attempt.Currency);
        var expectedBase = Money.ToMinorUnits(attempt.ExpectedAmount, attempt.Currency);

        if (chargedBase < expectedBase)
        {
            rejection = $"the provider charged {verification.Amount} but the attempt expected at least {attempt.ExpectedAmount}";

            return false;
        }

        rejection = null;

        return true;
    }

    private static void RebuildPaymentsMetadata(CheckoutSession session, IEnumerable<PaymentAttempt> attempts)
    {
        // The session's payment metadata is a pure projection of the durable ledger, rebuilt on every
        // reconciliation. Because the ledger is the source of truth, this is idempotent and can never
        // strand or double-count a confirmed charge, even if a previous reconciliation crashed midway.
        var metadata = new PaymentsMetadata();

        foreach (var attempt in attempts)
        {
            if (attempt.State != PaymentAttemptState.Succeeded || string.IsNullOrEmpty(attempt.TransactionId))
            {
                continue;
            }

            metadata.Payments[attempt.TransactionId] = new PaymentRecord
            {
                Status = PaymentStatus.Succeeded,
                Amount = attempt.ConfirmedAmount,
                TaxAmount = attempt.ConfirmedTaxAmount,
                TaxSnapshot = attempt.TaxSnapshot,
                Currency = attempt.Currency,
                ObligationId = attempt.ObligationId,
                GatewayId = attempt.ProviderKey,
                GatewayMode = attempt.GatewayMode,
                TransactionId = attempt.TransactionId,
            };
        }

        session.Put(metadata);
    }
}
