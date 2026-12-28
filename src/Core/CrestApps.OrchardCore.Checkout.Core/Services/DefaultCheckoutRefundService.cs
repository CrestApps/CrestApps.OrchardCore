using System.Linq;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Transactions.Core.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.Logging;
using OrchardCore;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Checkout.Core.Services;

/// <summary>
/// The default <see cref="ICheckoutRefundService"/>. It is the single authoritative entry point for
/// issuing a refund: it resolves the settled payment from the durable attempt ledger, derives the
/// refunded tax from the original payment's immutable tax snapshot (never from current rules), enforces
/// the remaining refundable amount, records the refund before calling the provider, and serializes
/// concurrent refunds of the same payment with a distributed lock so two nodes can never over-refund.
/// </summary>
public sealed class DefaultCheckoutRefundService : ICheckoutRefundService
{
    private const string RefundLockPrefix = "CHECKOUT_REFUND_";

    /// <summary>
    /// The failure code recorded on a refund that collected tax on the original payment but could not
    /// allocate the refunded tax from an immutable snapshot, so it must be settled by an operator instead
    /// of being refunded with a fabricated zero-tax allocation.
    /// </summary>
    private const string TaxAllocationUnavailableCode = "tax_allocation_unavailable";

    private readonly ICheckoutSessionStore _sessionStore;
    private readonly IPaymentAttemptStore _attemptStore;
    private readonly IPaymentRefundStore _refundStore;
    private readonly ICheckoutPaymentRefundProviderResolver _refundProviderResolver;
    private readonly IDistributedLock _distributedLock;
    private readonly IEnumerable<ITaxRefundCalculator> _taxRefundCalculators;
    private readonly IClock _clock;
    private readonly ISession _session;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultCheckoutRefundService"/> class.
    /// </summary>
    /// <param name="sessionStore">The checkout session store.</param>
    /// <param name="attemptStore">The durable payment attempt ledger.</param>
    /// <param name="refundStore">The durable refund ledger.</param>
    /// <param name="refundProviderResolver">The refund provider resolver.</param>
    /// <param name="distributedLock">The distributed lock used to serialize refunds of a payment.</param>
    /// <param name="taxRefundCalculators">The optional tax refund calculators contributed by the Taxation feature.</param>
    /// <param name="clock">The clock used for timestamps.</param>
    /// <param name="session">The session the refunds are saved in, before the provider is called and again once it answered.</param>
    /// <param name="serviceProvider">The provider the refund handlers are resolved from once a refund succeeds.</param>
    /// <param name="logger">The logger.</param>
    public DefaultCheckoutRefundService(
        ICheckoutSessionStore sessionStore,
        IPaymentAttemptStore attemptStore,
        IPaymentRefundStore refundStore,
        ICheckoutPaymentRefundProviderResolver refundProviderResolver,
        IDistributedLock distributedLock,
        IEnumerable<ITaxRefundCalculator> taxRefundCalculators,
        IClock clock,
        ISession session,
        IServiceProvider serviceProvider,
        ILogger<DefaultCheckoutRefundService> logger)
    {
        _sessionStore = sessionStore;
        _attemptStore = attemptStore;
        _refundStore = refundStore;
        _refundProviderResolver = refundProviderResolver;
        _distributedLock = distributedLock;
        _taxRefundCalculators = taxRefundCalculators;
        _clock = clock;
        _session = session;
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<PaymentRefund> RequestRefundAsync(RequestPaymentRefundContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentException.ThrowIfNullOrEmpty(context.SessionId);
        ArgumentException.ThrowIfNullOrEmpty(context.OriginalTransactionId);

        var session = await _sessionStore.GetAsync(context.SessionId, cancellationToken)
            ?? throw new InvalidOperationException($"Checkout session '{context.SessionId}' was not found.");

        var attempts = await _attemptStore.GetBySessionAsync(session.SessionId, cancellationToken);

        var attempt = attempts.FirstOrDefault(a =>
            a.State == PaymentAttemptState.Succeeded &&
            string.Equals(a.TransactionId, context.OriginalTransactionId, StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"No settled payment with transaction '{context.OriginalTransactionId}' was found on session '{context.SessionId}'.");

        var maxRefundableGross = (decimal)attempt.ConfirmedAmount + (decimal)attempt.ConfirmedTaxAmount;

        // Only one refund of the same payment may run at a time across all instances so two nodes can
        // never read each other's partial state and over-refund the charge.
        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(
            RefundLockPrefix + context.OriginalTransactionId,
            TimeSpan.FromSeconds(10),
            TimeSpan.FromMinutes(2));

        if (!locked)
        {
            throw new InvalidOperationException($"Could not acquire a refund lock for transaction '{context.OriginalTransactionId}'.");
        }

        await using (locker)
        {
            var priorRefunds = await _refundStore.GetByOriginalTransactionAsync(context.OriginalTransactionId, cancellationToken);

            var counted = priorRefunds
                .Where(r => r.Status is RefundStatus.Requested or RefundStatus.Pending or RefundStatus.Succeeded or RefundStatus.PendingManualReview)
                .ToList();

            // An identity-less aggregate is a charge-level refunded total observed out of band (for example a
            // refund issued from the provider dashboard with no per-refund detail). It overlaps the individual
            // refunds by an unknown amount, so it can neither be summed with them (which would over-count and
            // wrongly block a valid refund) nor be netted against them (which would under-count and risk an
            // over-refund). While such an aggregate is unresolved it is not safe to compute a remaining
            // balance, so a new automatic refund is refused until an operator reconciles it.
            if (counted.Any(r => IsAggregateObservation(r) && r.Status == RefundStatus.PendingManualReview))
            {
                throw new InvalidOperationException($"Payment '{context.OriginalTransactionId}' has an out-of-band refund pending manual review. Resolve it before requesting a new refund.");
            }

            // Only distinct, identifiable refunds are summed against the refundable balance. A resolved
            // aggregate has been reconciled by an operator into the identifiable records it covered, so it is
            // never double-counted here.
            var alreadyRefunded = counted
                .Where(r => !IsAggregateObservation(r))
                .Sum(r => r.RefundGrossAmount);

            var remaining = maxRefundableGross - alreadyRefunded;

            if (remaining <= 0)
            {
                throw new InvalidOperationException($"Payment '{context.OriginalTransactionId}' is already fully refunded.");
            }

            var requestedGross = CurrencyScale.Round(context.Amount ?? remaining, attempt.Currency);

            if (requestedGross <= 0)
            {
                throw new InvalidOperationException("The refund amount must be greater than zero.");
            }

            if (CurrencyScale.ToMinorUnits(requestedGross, attempt.Currency) > CurrencyScale.ToMinorUnits(remaining, attempt.Currency))
            {
                throw new InvalidOperationException($"The refund amount {requestedGross} exceeds the remaining refundable amount {remaining} for transaction '{context.OriginalTransactionId}'.");
            }

            var refund = BuildRefund(context, attempt, maxRefundableGross, alreadyRefunded, requestedGross);

            // Persist the refund BEFORE calling the provider so a crash can never strand a real refund.
            refund = await SaveRequestAsync(refund, cancellationToken);

            if (refund.Status == RefundStatus.PendingManualReview)
            {
                // The original payment collected tax but the refunded tax could not be allocated from an
                // immutable snapshot (for example the Taxation feature is disabled or the snapshot is
                // missing). Do not refund with a fabricated zero-tax allocation, which would corrupt the
                // tax ledger and audit trail. Leave it for an operator and never call the provider.
                if (_logger.IsEnabled(LogLevel.Warning))
                {
                    _logger.LogWarning(
                        "Refund '{RefundId}' for transaction '{TransactionId}' collected tax but no tax allocation is available; recorded for manual review.",
                        refund.ItemId,
                        context.OriginalTransactionId);
                }

                return refund;
            }

            var provider = _refundProviderResolver.GetProvider(attempt.ProviderKey);

            if (provider is null)
            {
                // The owning provider has no executable refund operation (for example an offline
                // commitment). Record the refund for an operator to settle manually rather than
                // pretending it was processed.
                refund.Status = RefundStatus.PendingManualReview;

                await _refundStore.UpdateAsync(refund, cancellationToken);
                await _session.SaveChangesAsync(cancellationToken);

                if (_logger.IsEnabled(LogLevel.Information))
                {
                    _logger.LogInformation(
                        "Refund '{RefundId}' for transaction '{TransactionId}' has no executable provider '{ProviderKey}' and was recorded for manual review.",
                        refund.ItemId,
                        context.OriginalTransactionId,
                        attempt.ProviderKey);
                }

                return refund;
            }

            var previousStatus = refund.Status;

            await ExecuteRefundAsync(provider, refund, attempt, context, cancellationToken);

            // The provider answered, so its answer is kept even when whoever asked for the refund is gone, and before the
            // lock is let go: the next refund of this payment counts it.
            await _refundStore.UpdateAsync(refund, CancellationToken.None);
            await _session.SaveChangesAsync(CancellationToken.None);
            await _serviceProvider.RefundSucceededAsync(refund, previousStatus, _logger, CancellationToken.None);

            return refund;
        }
    }

    // Commits the refund on its own rather than with the rest of the request. A request that couldn't save in the end, such
    // as because the order was changed at the same moment, would otherwise give money back that nothing says was.
    private async Task<PaymentRefund> SaveRequestAsync(PaymentRefund refund, CancellationToken cancellationToken)
    {
        try
        {
            await _refundStore.CreateAsync(refund, cancellationToken);
            await _session.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyException exception)
        {
            throw new InvalidOperationException($"The refund of transaction '{refund.OriginalTransactionId}' could not be recorded, so nothing was refunded.", exception);
        }

        // A session that failed to save once saves nothing any more, without saying so.
        return await _refundStore.FindByIdAsync(refund.ItemId, cancellationToken)
            ?? throw new InvalidOperationException($"The refund of transaction '{refund.OriginalTransactionId}' could not be recorded, so nothing was refunded.");
    }

    private PaymentRefund BuildRefund(
        RequestPaymentRefundContext context,
        PaymentAttempt attempt,
        decimal maxRefundableGross,
        decimal alreadyRefunded,
        decimal requestedGross)
    {
        var refundTax = 0m;
        var refundTaxable = requestedGross;
        IList<TaxLine> lines = [];
        var requiresManualTaxReview = false;

        // The confirmed ledger amount is the authoritative record of tax actually collected. The tax
        // snapshot may only be trusted to allocate the refund when it agrees with that authoritative
        // amount at currency minor-unit precision; otherwise allocating from the snapshot could refund
        // tax that was never collected (or the wrong amount).
        var confirmedTaxMinor = CurrencyScale.ToMinorUnits((decimal)attempt.ConfirmedTaxAmount, attempt.Currency);

        var calculator = _taxRefundCalculators.FirstOrDefault();
        var canAllocateTax = calculator is not null &&
            attempt.TaxSnapshot is not null &&
            attempt.TaxSnapshot.TaxAmount > 0m &&
            CurrencyScale.ToMinorUnits(attempt.TaxSnapshot.TaxAmount, attempt.Currency) == confirmedTaxMinor;

        if (canAllocateTax)
        {
            // A full refund of the whole charge reuses the snapshot's captured amounts exactly; a partial
            // refund allocates proportionally. Either way the tax comes from the historical snapshot.
            var isFullRefund = alreadyRefunded == 0m &&
                CurrencyScale.ToMinorUnits(requestedGross, attempt.Currency) == CurrencyScale.ToMinorUnits(maxRefundableGross, attempt.Currency);

            var taxResult = isFullRefund
                ? calculator.CalculateFullRefund(attempt.TaxSnapshot)
                : calculator.CalculateProportionalRefund(attempt.TaxSnapshot, requestedGross);

            refundTax = taxResult.RefundedTaxAmount;
            refundTaxable = taxResult.RefundedTaxableAmount;
            lines = taxResult.Lines ?? [];
        }
        else if (confirmedTaxMinor > 0)
        {
            // The original payment provably collected tax (the confirmed ledger amount is positive) but it
            // cannot be allocated from a trustworthy immutable snapshot (missing, disabled calculator, or a
            // snapshot that disagrees with the confirmed amount). Refunding a fabricated zero tax would
            // under-report the refunded tax liability, so route the refund to manual review instead.
            requiresManualTaxReview = true;
            refundTaxable = requestedGross;
        }

        var refund = new PaymentRefund
        {
            ItemId = IdGenerator.GenerateId(),
            SessionId = context.SessionId,
            ProviderKey = attempt.ProviderKey,
            OriginalAttemptId = attempt.ItemId,
            OriginalTransactionId = context.OriginalTransactionId,
            ObligationId = attempt.ObligationId,
            ReferenceType = string.IsNullOrEmpty(context.ReferenceId) ? null : context.ReferenceType,
            ReferenceId = string.IsNullOrEmpty(context.ReferenceId) ? null : context.ReferenceId,
            Currency = attempt.Currency,
            RefundGrossAmount = requestedGross,
            RefundTaxAmount = refundTax,
            RefundTaxableAmount = refundTaxable,
            TaxLines = lines,
            Reason = context.Reason,
            GatewayMode = attempt.GatewayMode,
            Status = requiresManualTaxReview ? RefundStatus.PendingManualReview : RefundStatus.Requested,
            FailureCode = requiresManualTaxReview ? TaxAllocationUnavailableCode : null,
            FailureReason = requiresManualTaxReview
                ? "The original payment collected tax but the refunded tax could not be allocated from an immutable tax snapshot."
                : null,
        };

        // The refund id seeds the provider idempotency key so retrying the same refund record never
        // double-refunds at the gateway.
        refund.IdempotencyKey = "refund_" + refund.ItemId;

        return refund;
    }

    private async Task ExecuteRefundAsync(
        ICheckoutPaymentRefundProvider provider,
        PaymentRefund refund,
        PaymentAttempt attempt,
        RequestPaymentRefundContext context,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await provider.RefundAsync(new RefundPaymentContext
            {
                OriginalTransactionId = context.OriginalTransactionId,
                OriginalProviderReference = attempt.ProviderReference,
                Amount = refund.RefundGrossAmount,
                Currency = refund.Currency,
                IdempotencyKey = refund.IdempotencyKey,
                Reason = refund.Reason,
                GatewayMode = attempt.GatewayMode,
            }, cancellationToken);

            refund.Status = result.Status;
            refund.ProviderRefundReference = result.ProviderRefundReference;
            refund.FailureCode = result.FailureCode;
            refund.FailureReason = result.FailureReason;

            if (result.Status is RefundStatus.Succeeded or RefundStatus.Failed or RefundStatus.Canceled)
            {
                refund.CompletedUtc = _clock.UtcNow;
            }
        }
        catch (Exception ex)
        {
            // The provider mutation is unconfirmed. Leave the refund non-terminal so a later
            // reconciliation or operator can resolve it rather than assuming success or failure.
            refund.Status = RefundStatus.Pending;
            refund.FailureReason = ex.Message;

            _logger.LogError(
                ex,
                "The refund '{RefundId}' for transaction '{TransactionId}' failed to complete against provider '{ProviderKey}' and was left pending.",
                refund.ItemId,
                context.OriginalTransactionId,
                attempt.ProviderKey);
        }
    }

    // Identifies a charge-level aggregate observation: a quarantined remote refund that carries no provider
    // reference. Such a record is a cumulative charge total rather than a distinct refund, so it must not be
    // summed alongside the individual refunds it already accounts for.
    private static bool IsAggregateObservation(PaymentRefund refund)
        => string.IsNullOrEmpty(refund.ProviderRefundReference) &&
           string.Equals(refund.FailureCode, CheckoutRefundFailureCodes.RemoteRefundWithoutLocalRequest, StringComparison.Ordinal);
}
