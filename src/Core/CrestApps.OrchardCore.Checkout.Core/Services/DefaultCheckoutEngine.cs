using System.Diagnostics;
using CrestApps.OrchardCore.Checkout.Core.Models;
using CrestApps.OrchardCore.Checkout.Core.Telemetry;
using CrestApps.OrchardCore.Checkout.Handlers;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Diagnostics;
using Microsoft.Extensions.Logging;
using OrchardCore;
using OrchardCore.Entities;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using ISession = YesSql.ISession;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;

namespace CrestApps.OrchardCore.Checkout.Core.Services;

/// <summary>
/// The default <see cref="ICheckoutEngine"/>. It owns every transition a checkout can make and is the only
/// component that talks to payment providers, the durable attempt ledger, and the reconciliation service.
/// </summary>
/// <remarks>
/// The ordering here is the whole point of the class:
/// <list type="number">
/// <item><description>A durable attempt is written before a provider is contacted, so a crash between the two
/// leaves a record to reconcile instead of an untracked charge.</description></item>
/// <item><description>The provider's reference is stored the moment it is returned, so the remote resource is
/// never orphaned.</description></item>
/// <item><description>Completion asks the provider what really happened rather than trusting a webhook, and
/// only runs the completion handlers once every obligation is confirmed.</description></item>
/// <item><description>When one obligation fails, the ones that already succeeded are compensated, so a
/// customer is never left having paid for half a purchase that was never fulfilled.</description></item>
/// </list>
/// </remarks>
public sealed partial class DefaultCheckoutEngine : ICheckoutEngine
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(2);

    private readonly ICheckoutSessionStore _sessionStore;
    private readonly IPaymentAttemptStore _attemptStore;
    private readonly ICheckoutPaymentProviderResolver _providerResolver;
    private readonly ICheckoutRecurringPaymentProviderResolver _recurringProviderResolver;
    private readonly ICheckoutReconciliationService _reconciliationService;
    private readonly ICheckoutRefundService _refundService;
    private readonly IEnumerable<ICheckoutHandler> _handlers;
    private readonly IEnumerable<ICheckoutPaymentGate> _paymentGates;
    private readonly IDistributedLock _distributedLock;
    private readonly ISession _session;
    private readonly IClock _clock;
    private readonly ILogger _logger;
    private readonly IPaymentIssueRecorder _paymentIssues;
    private readonly IPaymentDeclineRecorder _declineRecorder;

    // How long a begin that ended without the provider's answer holds off another payment method: long enough for the
    // provider to find a payment it may have made anyway (Stripe's search lags up to a minute behind).
    private static readonly TimeSpan _unansweredBeginWindow = TimeSpan.FromMinutes(2);

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultCheckoutEngine"/> class.
    /// </summary>
    /// <param name="sessionStore">The checkout session store.</param>
    /// <param name="attemptStore">The durable payment attempt ledger.</param>
    /// <param name="providerResolver">The payment provider resolver.</param>
    /// <param name="recurringProviderResolver">The resolver for providers that can establish recurring agreements.</param>
    /// <param name="reconciliationService">The service that verifies attempts against their providers.</param>
    /// <param name="refundService">The durable refund service used to compensate settled obligations.</param>
    /// <param name="handlers">The registered checkout handlers.</param>
    /// <param name="distributedLock">The lock used to serialize transitions of one session across nodes.</param>
    /// <param name="session">The YesSql session used to commit a transition while the lock is held.</param>
    /// <param name="clock">The clock used for timestamps.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="paymentGates">The gates that hold what a purchase needs before it is paid for, such as a coupon's use.</param>
    /// <param name="paymentRecorders">Records a refund that failed, for an operator to finish by hand, and counts a declined
    /// card payment for the card-testing protection.</param>
    public DefaultCheckoutEngine(
        ICheckoutSessionStore sessionStore,
        IPaymentAttemptStore attemptStore,
        ICheckoutPaymentProviderResolver providerResolver,
        ICheckoutRecurringPaymentProviderResolver recurringProviderResolver,
        ICheckoutReconciliationService reconciliationService,
        ICheckoutRefundService refundService,
        IEnumerable<ICheckoutHandler> handlers,
        IDistributedLock distributedLock,
        ISession session,
        IClock clock,
        ILogger<DefaultCheckoutEngine> logger,
        IEnumerable<ICheckoutPaymentGate> paymentGates = null,
        CheckoutPaymentRecorders paymentRecorders = null)
    {
        _declineRecorder = paymentRecorders?.Declines;
        // A host without the payment issue store still records issues in the log, so no caller needs a null check.
        _paymentIssues = paymentRecorders?.Issues ?? new LoggingPaymentIssueRecorder(logger);
        _sessionStore = sessionStore;
        _attemptStore = attemptStore;
        _providerResolver = providerResolver;
        _recurringProviderResolver = recurringProviderResolver;
        _reconciliationService = reconciliationService;
        _refundService = refundService;
        _handlers = handlers;
        _paymentGates = paymentGates ?? [];
        _distributedLock = distributedLock;
        _session = session;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<CheckoutSession> StartAsync(StartCheckoutRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var (referenceType, referenceId, references) = GetReferences(request);

        ArgumentException.ThrowIfNullOrEmpty(referenceType, nameof(request));

        // A return URL is rendered as a link on pages a guest can reach, so one that leads off the site would turn
        // the checkout into an open redirect. It is refused before anything is created.
        if (!string.IsNullOrWhiteSpace(request.ReturnUrl) && !CheckoutReturnInfo.IsLocalUrl(request.ReturnUrl.Trim()))
        {
            throw new ArgumentException($"The return URL '{request.ReturnUrl}' is not a local URL. Only a path on this site can be used as a checkout's return URL.", nameof(request));
        }

        var returnInfo = CreateReturnInfo(request);

        using var telemetry = CheckoutTelemetry.StartOperation(CheckoutTelemetry.OperationStart, sessionId: null);

        var session = await _sessionStore.NewAsync(
            referenceType,
            referenceId,
            references.Count > 0 ? null : request.ReferenceVersionId,
            newSession =>
            {
                // Before activation, because the handler of the reference type reads them to build what is paid for.
                foreach (var reference in references)
                {
                    newSession.References.Add(reference);
                }

                // Both are seeded before the flow is built, because both change what the checkout contains.
                // The chosen price decides what is charged and how often; a guest's contact details are the
                // only way a completed guest purchase can be receipted or chased.
                if (request.PriceSelection is not null)
                {
                    newSession.Put(request.PriceSelection);
                }

                if (request.Contact is not null && !string.IsNullOrEmpty(request.Contact.Email))
                {
                    newSession.Put(request.Contact);
                }

                if (returnInfo is not null)
                {
                    newSession.Put(returnInfo);
                }

                // Before activation, because the handler of the reference reads it to decide what is charged.
                if (request.Amount is decimal requestedAmount && requestedAmount > 0m)
                {
                    newSession.Put(new CheckoutRequestedAmount { Amount = requestedAmount });
                }

                // A session started for someone else belongs to them. Anything the store derived from the
                // current request (an administrator's identity, or a guest token issued to the browser that
                // happens to be making the call) does not describe this buyer, so it is dropped.
                if (!string.IsNullOrEmpty(request.OwnerId))
                {
                    newSession.OwnerId = request.OwnerId;
                    newSession.GuestTokenHash = null;
                    newSession.IPAddress = null;
                    newSession.AgentInfo = null;
                }
            },
            cancellationToken);

        await _sessionStore.SaveAsync(session, cancellationToken);

        telemetry.SetSpanTag(CheckoutTelemetry.SessionIdTag, session.SessionId);
        telemetry.Succeed();

        return session;
    }

    /// <inheritdoc/>
    public async Task<PaymentBeginOutcome> BeginPaymentAsync(string sessionId, BeginPaymentOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(sessionId);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrEmpty(options.ProviderKey);

        // The begin is counted on crestapps.checkout.payment.begin by provider, outcome and reason, so its span records
        // no duration of its own.
        using var telemetry = CheckoutTelemetry.StartOperation(CheckoutTelemetry.OperationBeginPayment, sessionId, recordDuration: false);

        try
        {
            return await BeginPaymentCoreAsync(sessionId, options, telemetry, cancellationToken);
        }
        catch (Exception exception)
        {
            telemetry.Fail(exception);
            CheckoutTelemetry.RecordPaymentBegin(CrestAppsOrchardCoreTelemetry.Unknown, telemetry.Outcome);

            throw;
        }
    }

    private async Task<PaymentBeginOutcome> BeginPaymentCoreAsync(string sessionId, BeginPaymentOptions options, TelemetryScope telemetry, CancellationToken cancellationToken)
    {
        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(CheckoutConstants.SessionLockPrefix + sessionId, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            // Another request is already beginning payment for this session. Refusing is safer than racing:
            // two concurrent begins could create two sets of attempts and charge the customer twice.
            return Refused(telemetry, provider: null, "busy", PaymentBeginOutcome.Failure("Your payment is already being processed. Please wait a moment before trying again."));
        }

        await using (locker)
        {
            var session = await ReadStoredAsync(sessionId, withPayments: false, cancellationToken);

            if (session is null)
            {
                return Refused(telemetry, provider: null, "not_found", PaymentBeginOutcome.Failure("The checkout could not be found."));
            }

            if (IsTerminal(session.Status))
            {
                return Refused(telemetry, provider: null, "finalized", PaymentBeginOutcome.Failure("This checkout has already been finalized."));
            }

            if (!session.TryGet<CheckoutInvoice>(out var invoice))
            {
                return Refused(telemetry, provider: null, "no_invoice", PaymentBeginOutcome.Failure("The checkout has no invoice to pay."));
            }

            var provider = _providerResolver.GetProvider(options.ProviderKey);

            // A provider the store turned off, or one this checkout can't use, is refused here too: the payment step
            // leaves it out, but a request can name any provider.
            if (provider is null || !await CheckoutPaymentMethodSelector.IsAvailableAsync(provider, session, cancellationToken))
            {
                return Refused(telemetry, provider, "provider_unavailable", PaymentBeginOutcome.Failure("The selected payment method is not available."));
            }

            await KeepClientNetworkAsync(session, options.ClientNetworkKey, options.ClientNetworkIsProxy, cancellationToken);

            if (RefuseUnsupportedBeforeGates(telemetry, provider, session, invoice) is { } unsupported)
            {
                return unsupported;
            }

            // What the purchase needs is held before any provider is contacted, so a buyer who can't have it, such as
            // a promotion code's last use, is told before paying rather than charged for something already gone.
            var gate = await RunPaymentGatesAsync(session, options.ProviderKey, CheckoutPaymentDataKeys.IsSet(options.ProviderData, CheckoutPaymentDataKeys.OffSession), cancellationToken);

            if (gate.IsRefused)
            {
                var refused = PaymentBeginOutcome.Failure(gate.ErrorMessage);
                refused.InvoiceChanged = gate.InvoiceChanged;
                refused.RequiresNewCheckout = gate.RequiresNewCheckout;

                return Refused(telemetry, provider, "gate_refused", refused);
            }

            // A gate may have changed the invoice (it saves the session when it does), so it is read again.
            session.TryGet(out invoice);

            var expectedObligations = CheckoutObligations.GetExpectedObligationIds(invoice);

            if (expectedObligations.Count == 0)
            {
                // Nothing is owed, so there is nothing to begin. The checkout can complete directly.
                telemetry.SetOutcome(CrestAppsOrchardCoreTelemetry.OutcomeSkipped);
                CheckoutTelemetry.RecordPaymentBegin(CheckoutTelemetry.GetProviderTag(provider), CrestAppsOrchardCoreTelemetry.OutcomeSkipped, "nothing_due");

                return new PaymentBeginOutcome { Succeeded = true };
            }

            if (!TryValidateCapabilities(provider, expectedObligations, session.SettlesExistingBalance, session.SavePaymentMethod, out var capabilityError))
            {
                return Refused(telemetry, provider, "unsupported", PaymentBeginOutcome.Failure(capabilityError));
            }

            if (session.SavePaymentMethod)
            {
                // The session, not the browser, decides that the card is kept: the remaining payments of what the
                // customer agreed to are charged to it without them present.
                options = WithSavedPaymentMethod(options);
            }

            var existingAttempts = (await _attemptStore.GetBySessionAsync(sessionId, cancellationToken)).ToList();

            var outcome = new PaymentBeginOutcome { Succeeded = true };

            foreach (var obligationId in expectedObligations)
            {
                var begunObligation = await BeginObligationAsync(
                    session,
                    invoice,
                    provider,
                    obligationId,
                    existingAttempts,
                    options,
                    cancellationToken);

                outcome.CardBrand ??= begunObligation.CardBrand;

                if (begunObligation.Step is null)
                {
                    return await ProviderRefusedAsync(telemetry, session, provider, begunObligation, options, cancellationToken);
                }

                outcome.Steps.Add(begunObligation.Step);
            }

            session.Status = CheckoutSessionStatus.AwaitingProvider;
            session.ModifiedUtc = _clock.UtcNow;

            await _sessionStore.SaveAsync(session, cancellationToken);

            // Commit while the lock is still held so a concurrent begin observes the attempts this one
            // created instead of creating a second set.
            await _session.SaveChangesAsync(cancellationToken);

            var begun = outcome.Steps.Any(step => step.RequiresAction)
                ? CheckoutTelemetry.PaymentBeginRequiresAction
                : CheckoutTelemetry.PaymentBeginOk;

            telemetry.SetOutcome(begun);
            CheckoutTelemetry.RecordPaymentBegin(CheckoutTelemetry.GetProviderTag(provider), begun);

            return outcome;
        }
    }

    // Records a payment that was refused before any provider was asked, and returns the refusal.
    private static PaymentBeginOutcome Refused(TelemetryScope telemetry, ICheckoutPaymentProvider provider, string reason, PaymentBeginOutcome outcome)
    {
        telemetry.SetOutcome(CheckoutTelemetry.PaymentBeginRefused);
        telemetry.SetSpanTag(CrestAppsOrchardCoreTelemetry.ReasonTag, reason);
        CheckoutTelemetry.RecordPaymentBegin(CheckoutTelemetry.GetProviderTag(provider), CheckoutTelemetry.PaymentBeginRefused, reason);

        return outcome;
    }

    /// <inheritdoc/>
    public async Task<CheckoutCompletionResult> TryCompleteAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(sessionId);

        using var telemetry = CheckoutTelemetry.StartOperation(CheckoutTelemetry.OperationComplete, sessionId);

        try
        {
            var result = await TryCompleteCoreAsync(sessionId, cancellationToken);

            CheckoutTelemetry.SetResult(telemetry, result.Status);

            return result;
        }
        catch (Exception exception)
        {
            telemetry.Fail(exception);

            throw;
        }
    }

    private async Task<CheckoutCompletionResult> TryCompleteCoreAsync(string sessionId, CancellationToken cancellationToken)
    {
        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(CheckoutConstants.SessionLockPrefix + sessionId, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            // Someone else is completing this checkout right now. Report it as pending so the caller retries
            // rather than showing the customer a failure for a checkout that is about to succeed.
            return new CheckoutCompletionResult { Status = CheckoutCompletionStatus.Pending };
        }

        await using (locker)
        {
            var session = await ReadStoredAsync(sessionId, withPayments: false, cancellationToken);

            if (GetFinishedResult(session) is { } finished)
            {
                if (session is not null && session.Status != CheckoutSessionStatus.Completed)
                {
                    await ReleaseEndedAsync(session, cancellationToken);
                }

                return finished;
            }

            var flow = new CheckoutFlow(session);

            var blockingStep = GetFirstIncompleteStep(session);

            if (blockingStep is not null)
            {
                return new CheckoutCompletionResult
                {
                    Status = CheckoutCompletionStatus.Blocked,
                    BlockingStepKey = blockingStep.Key,
                };
            }

            if (!session.TryGet<CheckoutInvoice>(out var invoice))
            {
                return Failed(session, "The checkout has no invoice.");
            }

            var expectedObligations = CheckoutObligations.GetExpectedObligationIds(invoice);

            // A checkout with nothing to pay never begins a payment, so what it needs is held here instead, before it
            // completes.
            if (expectedObligations.Count == 0)
            {
                var gate = await RunPaymentGatesAsync(session, providerKey: null, offSession: false, cancellationToken);

                if (gate.IsRefused)
                {
                    return new CheckoutCompletionResult
                    {
                        Status = CheckoutCompletionStatus.Blocked,
                        BlockingStepKey = CheckoutConstants.PaymentStepKey,
                        ErrorMessage = gate.ErrorMessage,
                    };
                }

                session.TryGet(out invoice);
                expectedObligations = CheckoutObligations.GetExpectedObligationIds(invoice);

                if (expectedObligations.Count == 0)
                {
                    await SupersedeUnexpectedAttemptsAsync(session, expectedObligations, cancellationToken);
                }
            }

            var reconciliation = await _reconciliationService.ReconcileAsync(session, expectedObligations, cancellationToken);

            if (reconciliation.FailedObligationIds.Count > 0)
            {
                await CompensateAsync(session, reconciliation.SettledObligationIds, cancellationToken);

                return await FailAsync(session, flow, "The payment was declined.", cancellationToken);
            }

            if (!reconciliation.IsFullySettled)
            {
                return await WaitForProviderAsync(session, reconciliation, cancellationToken);
            }

            // A payment is checked against the invoice when it begins, but the buyer can change the checkout afterwards
            // (shipping, an order bump, a taxed address) and confirm the payment they already began. What settled is
            // checked again against the invoice as it is now, so a purchase is never completed for less than it costs.
            var shortfall = await FindShortfallAsync(session, invoice, reconciliation.SettledObligationIds, cancellationToken);

            if (shortfall is not null)
            {
                _logger.LogWarning(
                    "Obligation '{ObligationId}' of checkout '{SessionId}' settled {Paid} {Currency} but the invoice now asks {Due}; the checkout is not completed and the payment is refunded.",
                    shortfall.Value.ObligationId,
                    session.SessionId,
                    shortfall.Value.Paid,
                    invoice.Currency,
                    shortfall.Value.Due);

                await _paymentIssues.RecordAsync(new PaymentIssue
                {
                    Kind = PaymentIssueKinds.PaymentShortOfInvoice,
                    Message = "The checkout changed after its payment was begun and the payment no longer covered it, so the checkout was not completed and the payment was refunded.",
                    ReferenceType = "CheckoutSession",
                    ReferenceId = session.SessionId,
                    ProviderKey = shortfall.Value.ProviderKey,
                    ProviderReference = shortfall.Value.TransactionId,
                    Amount = shortfall.Value.Paid,
                    Currency = invoice.Currency,
                }, cancellationToken);

                await CompensateAsync(session, reconciliation.SettledObligationIds, cancellationToken);

                return await FailAsync(session, flow, "The checkout changed after the payment was started, so the payment was refunded. Please pay again for the new total.", cancellationToken);
            }

            // Every obligation is confirmed. That fact is committed before anything is fulfilled, so a
            // fulfillment that fails cannot discard the provider's confirmations along with its own writes;
            // the sweep then retries the fulfillment against attempts it can trust.
            if (session.Status != CheckoutSessionStatus.PaymentPending)
            {
                session.Status = CheckoutSessionStatus.PaymentPending;
                session.ModifiedUtc = _clock.UtcNow;

                await _sessionStore.SaveAsync(session, cancellationToken);
            }

            await _session.SaveChangesAsync(cancellationToken);

            return await CompleteAsync(session, flow, cancellationToken);
        }
    }

    // Gives each gate its say. A gate that refuses and changed the invoice has the session saved, so the buyer sees
    // the new total; anything the gates wrote is committed while the session's lock is still held.
    private async Task<CheckoutPaymentBeginningContext> RunPaymentGatesAsync(CheckoutSession session, string providerKey, bool offSession, CancellationToken cancellationToken)
    {
        var context = new CheckoutPaymentBeginningContext(new CheckoutFlow(session), providerKey) { IsOffSession = offSession };

        foreach (var gate in _paymentGates)
        {
            try
            {
                await gate.BeginningAsync(context, cancellationToken);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "The payment gate '{Gate}' failed for checkout '{SessionId}'.", gate.GetType().Name, session.SessionId);

                context.Refuse("The payment could not be started. Please try again.");
            }

            if (context.IsRefused)
            {
                break;
            }
        }

        if (context.InvoiceChanged || context.CheckoutChanged)
        {
            session.ModifiedUtc = _clock.UtcNow;

            await _sessionStore.SaveAsync(session, cancellationToken);
            await _session.SaveChangesAsync(cancellationToken);
        }

        return context;
    }

    /// <inheritdoc/>
    public Task<CheckoutCompletionResult> CancelAsync(string sessionId, string reason, CancellationToken cancellationToken = default)
        => CancelAsync(sessionId, reason, CancelRule.Always, cancellationToken);

    /// <inheritdoc/>
    public Task<CheckoutCompletionResult> CancelUnlessPaidAsync(string sessionId, string reason, CancellationToken cancellationToken = default)
        => CancelAsync(sessionId, reason, CancelRule.UnlessPaid, cancellationToken);

    /// <inheritdoc/>
    public Task<CheckoutCompletionResult> CloseUnpaidAsync(string sessionId, string reason, CancellationToken cancellationToken = default)
        => CancelAsync(sessionId, reason, CancelRule.WhenNothingCanBePaid, cancellationToken);

    private async Task<CheckoutCompletionResult> CancelAsync(string sessionId, string reason, CancelRule rule, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(sessionId);

        using var telemetry = CheckoutTelemetry.StartOperation(CheckoutTelemetry.OperationCancel, sessionId);

        try
        {
            var result = await CancelCoreAsync(sessionId, reason, rule, cancellationToken);

            CheckoutTelemetry.SetResult(telemetry, result.Status);

            return result;
        }
        catch (Exception exception)
        {
            telemetry.Fail(exception);

            throw;
        }
    }

    private async Task<CheckoutCompletionResult> CancelCoreAsync(string sessionId, string reason, CancelRule rule, CancellationToken cancellationToken)
    {
        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(CheckoutConstants.SessionLockPrefix + sessionId, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return new CheckoutCompletionResult { Status = CheckoutCompletionStatus.Pending };
        }

        await using (locker)
        {
            var session = await ReadStoredAsync(sessionId, withPayments: true, cancellationToken);

            if (session is null)
            {
                return new CheckoutCompletionResult { Status = CheckoutCompletionStatus.NotFound };
            }

            if (session.Status == CheckoutSessionStatus.Completed)
            {
                // A completed checkout is not cancelable; reversing it is a refund, which is a money movement
                // the caller has to request explicitly through the refund service.
                return new CheckoutCompletionResult { Status = CheckoutCompletionStatus.AlreadyCompleted };
            }

            if (session.Status == CheckoutSessionStatus.Canceled)
            {
                return new CheckoutCompletionResult { Status = CheckoutCompletionStatus.Canceled };
            }

            if (!await MayCancelAsync(session, reason, rule, cancellationToken))
            {
                return new CheckoutCompletionResult { Status = CheckoutCompletionStatus.Pending };
            }

            await EndAsCanceledAsync(session, reason, cancellationToken);

            CheckoutTelemetry.RecordSessionEnded(CheckoutTelemetry.SessionCancelled, session.ModifiedUtc - session.CreatedUtc);

            // The cancellation is durable before the handlers hear of it, and a handler that fails can't undo it;
            // whatever they let go is committed with it, still inside the lock.
            await _handlers.InvokeAsync((handler, context) => handler.CanceledAsync(context), new CheckoutFlowCanceledContext(new CheckoutFlow(session), reason), _logger);
            await CommitHandlerWorkAsync(session, CancellationToken.None);

            if (rule != CancelRule.WhenNothingCanBePaid)
            {
                await CancelOpenPaymentsAsync(session, reason);
            }

            return new CheckoutCompletionResult { Status = CheckoutCompletionStatus.Canceled };
        }
    }

    /// <inheritdoc/>
    public async Task<CheckoutCompletionResult> ExpireAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(sessionId);

        using var telemetry = CheckoutTelemetry.StartOperation(CheckoutTelemetry.OperationExpire, sessionId);

        try
        {
            var result = await ExpireCoreAsync(sessionId, cancellationToken);

            CheckoutTelemetry.SetResult(telemetry, result.Status);

            return result;
        }
        catch (Exception exception)
        {
            telemetry.Fail(exception);

            throw;
        }
    }

    private async Task<CheckoutCompletionResult> ExpireCoreAsync(string sessionId, CancellationToken cancellationToken)
    {
        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(CheckoutConstants.SessionLockPrefix + sessionId, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return new CheckoutCompletionResult { Status = CheckoutCompletionStatus.Pending };
        }

        await using (locker)
        {
            var session = await ReadStoredAsync(sessionId, withPayments: false, cancellationToken);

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
                // Nothing was expired: the checkout had ended before. The message tells the sweep not to count it.
                return new CheckoutCompletionResult
                {
                    Status = CheckoutCompletionStatus.Canceled,
                    ErrorMessage = "The checkout had already ended.",
                };
            }

            // Money that was actually taken is never expired away. A checkout with a confirmed attempt is
            // an unfulfilled purchase, which is the sweep's job to finish, not this method's job to close. Neither is money
            // that may have been taken: a payment in flight ends the checkout one way or the other. One its provider won't
            // close is waited on for a bounded time.
            if (!await TryVoidAttemptsAsync(session, "The checkout expired before it was completed.", cancellationToken) &&
                await KeepWhileStillPayingAsync(session, cancellationToken))
            {
                return new CheckoutCompletionResult { Status = CheckoutCompletionStatus.Pending };
            }

            session.Status = CheckoutSessionStatus.Expired;
            session.ModifiedUtc = _clock.UtcNow;

            await _sessionStore.SaveAsync(session, cancellationToken);
            await _session.SaveChangesAsync(cancellationToken);

            CheckoutTelemetry.RecordSessionEnded(CheckoutTelemetry.SessionExpired, session.ModifiedUtc - session.CreatedUtc);

            await _handlers.InvokeAsync((handler, context) => handler.ExpiredAsync(context), new CheckoutFlowExpiredContext(new CheckoutFlow(session)), _logger);
            await CommitHandlerWorkAsync(session, cancellationToken);

            return new CheckoutCompletionResult { Status = CheckoutCompletionStatus.Canceled };
        }
    }

    // What the checkout pays for: one reference, or several of one type. A list of one is the single reference, so that
    // checkout is exactly the one a caller naming the reference directly gets.
    private static (string ReferenceType, string ReferenceId, List<CheckoutReference> References) GetReferences(StartCheckoutRequest request)
    {
        if (request.References is not { Count: > 0 })
        {
            return (request.ReferenceType, request.ReferenceId, []);
        }

        if (!string.IsNullOrEmpty(request.ReferenceId))
        {
            throw new ArgumentException("A checkout names what it pays for either by its reference id or by its references, not both.", nameof(request));
        }

        var references = new List<CheckoutReference>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var referenceType = request.ReferenceType;

        foreach (var reference in request.References)
        {
            if (reference is null || string.IsNullOrEmpty(reference.ReferenceType) || string.IsNullOrEmpty(reference.ReferenceId))
            {
                throw new ArgumentException("Every reference of a checkout needs a reference type and a reference id.", nameof(request));
            }

            if (string.IsNullOrEmpty(referenceType))
            {
                referenceType = reference.ReferenceType;
            }
            else if (!string.Equals(referenceType, reference.ReferenceType, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException("Every reference of a checkout must be of the same reference type.", nameof(request));
            }

            if (!ids.Add(reference.ReferenceId))
            {
                throw new ArgumentException($"The reference '{reference.ReferenceId}' appears more than once. A checkout pays for each thing once.", nameof(request));
            }

            references.Add(new CheckoutReference
            {
                ReferenceType = referenceType,
                ReferenceId = reference.ReferenceId,
            });
        }

        return references.Count == 1
            ? (referenceType, references[0].ReferenceId, [])
            : (referenceType, null, references);
    }

    // Captures where the customer returns to and what the confirmation is headed, or null when the caller set none.
    private static CheckoutReturnInfo CreateReturnInfo(StartCheckoutRequest request)
    {
        var returnUrl = string.IsNullOrWhiteSpace(request.ReturnUrl) ? null : request.ReturnUrl.Trim();
        var returnText = string.IsNullOrWhiteSpace(request.ReturnText) ? null : request.ReturnText.Trim();
        var title = string.IsNullOrWhiteSpace(request.Title) ? null : request.Title.Trim();

        if (returnUrl is null && returnText is null && title is null)
        {
            return null;
        }

        return new CheckoutReturnInfo
        {
            ReturnUrl = returnUrl,
            ReturnText = returnText,
            Title = title,
        };
    }

    // Begins (or resumes) one obligation. An obligation that already has a non-failed attempt is resumed
    // rather than re-created, which is what makes a refreshed payment page or a double submit safe.
    private async Task<BegunObligation> BeginObligationAsync(
        CheckoutSession session,
        CheckoutInvoice invoice,
        ICheckoutPaymentProvider provider,
        string obligationId,
        List<PaymentAttempt> existingAttempts,
        BeginPaymentOptions options,
        CancellationToken cancellationToken)
    {
        var attempt = existingAttempts.FirstOrDefault(candidate =>
            string.Equals(candidate.ObligationId, obligationId, StringComparison.Ordinal) &&
            string.Equals(candidate.ProviderKey, provider.Key, StringComparison.OrdinalIgnoreCase) &&
            candidate.State is PaymentAttemptState.Created or PaymentAttemptState.Pending or PaymentAttemptState.Succeeded);

        // An attempt begun for a different total, before the buyer applied a gift card or a code, is not resumed: it
        // would charge what the invoice no longer asks for. It's set aside, and a new one is made for the new total; one
        // that can't be set aside is left, and no second payment is begun next to it.
        if (attempt?.State is PaymentAttemptState.Created or PaymentAttemptState.Pending && !MatchesInvoice(attempt, invoice))
        {
            if (!await TrySupersedeAsync(session, attempt, cancellationToken))
            {
                return new BegunObligation
                {
                    ProviderError = "A payment for this checkout is already under way. Finish it, or try again in a few minutes.",
                };
            }

            attempt = null;
        }

        if (attempt?.State == PaymentAttemptState.Succeeded)
        {
            // Already paid. Nothing for the client to do for this obligation.
            return new BegunObligation
            {
                Step = new PaymentBeginStep
                {
                    ObligationId = obligationId,
                    AttemptId = attempt.ItemId,
                    RequiresAction = false,
                },
            };
        }

        // The provider has the payment and is settling it, or the server charged it without the payer: asking again, or
        // letting someone pay it in a browser, could take the money twice.
        if (attempt?.SettlingUtc is not null)
        {
            return new BegunObligation
            {
                Step = new PaymentBeginStep
                {
                    ObligationId = obligationId,
                    AttemptId = attempt.ItemId,
                    RequiresAction = false,
                },
            };
        }

        if (attempt is { IsOffSession: true } && !CheckoutPaymentDataKeys.IsSet(options.ProviderData, CheckoutPaymentDataKeys.OffSession))
        {
            return new BegunObligation
            {
                ProviderError = "A payment for this is still being processed. Please wait until it's confirmed before paying again.",
            };
        }

        // One obligation is paid one way. A payment begun with another provider (an agent's card waiting on the bank,
        // then the buyer paying with something else in the browser) is set aside first, and only when that provider
        // confirms it's canceled; otherwise both could settle and the buyer would pay twice.
        if (attempt is null && !await TryReleaseOtherProvidersAsync(session, provider.Key, obligationId, existingAttempts, cancellationToken))
        {
            return new BegunObligation
            {
                ProviderError = "A payment for this checkout is already under way with another payment method. Finish it, or try again in a few minutes.",
            };
        }

        attempt ??= await CreateStoredAttemptAsync(session, invoice, provider, obligationId, existingAttempts, options, cancellationToken);

        var offSession = CheckoutPaymentDataKeys.IsSet(options.ProviderData, CheckoutPaymentDataKeys.OffSession);

        // The provider can take the money in this very call, with nobody in a browser to finish or see it.
        var takesMoneyNow = offSession || CheckoutPaymentDataKeys.GetValue(options.ProviderData, CheckoutPaymentDataKeys.DelegatedCredential) is not null;

        // The same charge was sent before and never answered, so only an answer about the money ends the doubt.
        var wasUnanswered = attempt.IsUnanswered;

        attempt.AskedUtc = _clock.UtcNow;

        if (takesMoneyNow)
        {
            // Committed, not only staged, before the provider is asked. A process that stops during the call leaves an
            // attempt that says the money may have been taken, and the next charge repeats this one, with the same
            // idempotency key, instead of making another.
            attempt.IsUnanswered = true;
            attempt.IsOffSession = offSession;

            if (offSession)
            {
                attempt.CustomerReference = CheckoutPaymentDataKeys.GetValue(options.ProviderData, CheckoutPaymentDataKeys.SavedCustomerReference);
                attempt.PaymentMethodReference = CheckoutPaymentDataKeys.GetValue(options.ProviderData, CheckoutPaymentDataKeys.SavedPaymentMethodReference);
            }

            await _attemptStore.UpdateAsync(attempt, cancellationToken);
            await _session.SaveChangesAsync(cancellationToken);
        }

        PaymentBeginResult result;

        try
        {
            // A recurring obligation establishes a billing agreement rather than taking a single charge, so it
            // is routed to the provider's recurring capability. Falling back to the one-time path would create
            // a single charge and silently never bill the customer again.
            var interval = TryGetRecurringInterval(invoice, obligationId);

            result = interval is null
                ? await provider.BeginAsync(
                    new BeginPaymentContext
                    {
                        Session = session,
                        Attempt = attempt,
                        Invoice = invoice,

                        // The same client data the recurring path gets. A checkout that carries both a
                        // one-time and a recurring obligation confirms both with the one payment method the
                        // browser tokenized, and the provider can only honor that if it can see it.
                        ProviderData = options.ProviderData,
                        ReturnUrl = options.ReturnUrl,
                        CancelUrl = options.CancelUrl,
                    },
                    cancellationToken)
                : await BeginRecurringAsync(session, invoice, provider, attempt, interval, options, cancellationToken);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Provider '{ProviderKey}' threw while beginning obligation '{ObligationId}' of checkout '{SessionId}'.", provider.Key, obligationId, session.SessionId);

            // A call that takes the money and throws says nothing about the money.
            return new BegunObligation { OutcomeUnknown = takesMoneyNow };
        }

        if (!result.Succeeded)
        {
            _logger.LogWarning("Provider '{ProviderKey}' refused to begin obligation '{ObligationId}' of checkout '{SessionId}': {Error}", provider.Key, obligationId, session.SessionId, result.ErrorMessage);

            // A charge sent before and never answered is ended only by an answer about the money. A refusal of the request
            // itself, such as one the provider gives before it looks at the idempotency key, isn't one.
            var declined = result.Declined && !(wasUnanswered && result.RefusedBeforeCharging);

            if (declined)
            {
                await RecordDeclinedAsync(session, attempt, result, options, cancellationToken);
            }

            // A provider that didn't start the charge took nothing, unless the same charge was sent before and never
            // answered: refusing to start it now says nothing about that one.
            var outcomeUnknown = !declined && (result.OutcomeUnknown || wasUnanswered);

            if (!declined && (takesMoneyNow || attempt.IsUnanswered))
            {
                attempt.IsUnanswered = outcomeUnknown;
                attempt.FailureReason = result.ErrorMessage;

                if (outcomeUnknown && !string.IsNullOrEmpty(result.ProviderReference))
                {
                    attempt.ProviderReference = result.ProviderReference;
                }
                else if (offSession && !outcomeUnknown)
                {
                    // Nothing was taken, and no buyer comes back to it. It is closed in the save that says so: left open, it would
                    // look like money on its way, and nobody could close it if the process stopped here.
                    attempt.State = PaymentAttemptState.Failed;
                    attempt.FailureKind = result.FailureKind;
                }

                await _attemptStore.UpdateAsync(attempt, cancellationToken);
            }

            return new BegunObligation
            {
                ProviderError = result.ErrorMessage,
                Declined = declined,
                RequiresAuthentication = declined && result.RequiresAuthentication,
                OutcomeUnknown = outcomeUnknown,
                FailureKind = result.FailureKind,
                CardBrand = result.CardBrand,
            };
        }

        // Record the provider's reference immediately so the remote resource can always be found again,
        // even if the rest of this checkout fails.
        attempt.ProviderReference = result.ProviderReference;
        attempt.State = PaymentAttemptState.Pending;

        if (attempt.IsUnanswered)
        {
            attempt.IsUnanswered = false;
            attempt.FailureReason = null;
        }

        await _attemptStore.UpdateAsync(attempt, cancellationToken);

        return new BegunObligation
        {
            Step = new PaymentBeginStep
            {
                ObligationId = obligationId,
                AttemptId = attempt.ItemId,
                ClientSecret = result.ClientSecret,
                RedirectUrl = result.RedirectUrl,
                RequiresAction = result.RequiresAction || !string.IsNullOrEmpty(result.RedirectUrl),
            },
            CardBrand = result.CardBrand,
        };
    }

    // What came of beginning one obligation: the step the client takes, or why there is none.
    private sealed class BegunObligation
    {
        public PaymentBeginStep Step { get; init; }

        public string ProviderError { get; init; }

        public bool Declined { get; init; }

        public bool RequiresAuthentication { get; init; }

        public bool OutcomeUnknown { get; init; }

        public string FailureKind { get; init; }

        public string CardBrand { get; init; }
    }

    // Establishes the recurring agreement for one interval. A provider whose capabilities claim recurring
    // support but which ships no recurring implementation is refused here rather than silently taking a single
    // charge for something the customer expects to renew.
    private async Task<PaymentBeginResult> BeginRecurringAsync(
        CheckoutSession session,
        CheckoutInvoice invoice,
        ICheckoutPaymentProvider provider,
        PaymentAttempt attempt,
        BillingDurationKey interval,
        BeginPaymentOptions options,
        CancellationToken cancellationToken)
    {
        var recurringProvider = _recurringProviderResolver.GetProvider(provider.Key);

        if (recurringProvider is null)
        {
            return PaymentBeginResult.Failure($"The payment method '{provider.Key}' cannot set up a recurring payment.");
        }

        invoice.GetRecurringGroups().TryGetValue(interval, out var lineItems);
        lineItems ??= [];

        var deferralDays = CheckoutObligations.GetDeferralDays(lineItems);

        return await recurringProvider.BeginRecurringAsync(
            new BeginRecurringPaymentContext
            {
                Session = session,
                Attempt = attempt,
                Invoice = invoice,
                Interval = interval,
                LineItems = lineItems,

                // A trial and a delayed start both mean the gateway starts billing later. The longest one
                // wins: billing before the trial promised on any line has run out produces a chargeback.
                TrialDays = deferralDays > 0 ? deferralDays : null,

                // The gateway prices the agreement from the full cycle amount, never from what is due now.
                // Pricing it from the attempt would bill a first-cycle discount, or a trial's zero, forever.
                CycleAmount = CheckoutObligations.GetCycleAmount(lineItems, invoice.Currency),
                FirstCycleAmount = attempt.ExpectedAmount,
                ProviderData = options.ProviderData,
                ReturnUrl = options.ReturnUrl,
                CancelUrl = options.CancelUrl,
            },
            cancellationToken);
    }

    // Maps an obligation id back to the billing interval it settles, or null when it is the one-time amount.
    private static BillingDurationKey TryGetRecurringInterval(CheckoutInvoice invoice, string obligationId)
        => CheckoutObligations.TryGetRecurringGroup(invoice, obligationId, out var interval, out _) ? interval : null;

    // Returns the first settled obligation whose confirmed payments add up to less than the invoice now asks for it,
    // in minor units. A provider that reports no authoritative amount is held to what its attempt expected, which is
    // what reconciliation records as its confirmed amount.
    private async Task<(string ObligationId, decimal Paid, decimal Due, string ProviderKey, string TransactionId)?> FindShortfallAsync(
        CheckoutSession session,
        CheckoutInvoice invoice,
        IEnumerable<string> settledObligationIds,
        CancellationToken cancellationToken)
    {
        var settled = settledObligationIds.ToHashSet(StringComparer.Ordinal);

        if (settled.Count == 0)
        {
            return null;
        }

        var attempts = await _attemptStore.GetBySessionAsync(session.SessionId, cancellationToken);

        foreach (var group in attempts
            .Where(attempt => attempt.State == PaymentAttemptState.Succeeded &&
                !string.IsNullOrEmpty(attempt.TransactionId) &&
                settled.Contains(attempt.ObligationId))
            .GroupBy(attempt => attempt.ObligationId, StringComparer.Ordinal))
        {
            var (amount, taxAmount) = GetObligationAmounts(invoice, group.Key);
            var due = amount + taxAmount;
            var paid = group.Sum(attempt => attempt.ConfirmedAmount + attempt.ConfirmedTaxAmount);

            if (Money.ToMinorUnits(paid, invoice.Currency) < Money.ToMinorUnits(due, invoice.Currency))
            {
                // The store gives attempts back in no set order, so the latest payment is found by when it was made.
                var last = group.MaxBy(attempt => (attempt.CreatedUtc, attempt.UpdatedUtc));

                return (group.Key, paid, due, last.ProviderKey, last.TransactionId);
            }
        }

        return null;
    }

    // An off-session payment is marked on its attempt, so a decline reported later by a webhook or the sweep is not counted
    // against the payer.
    private static PaymentAttempt CreateAttempt(CheckoutSession session, CheckoutInvoice invoice, string providerKey, string obligationId, bool offSession)
    {
        var (amount, taxAmount) = GetObligationAmounts(invoice, obligationId);

        var attempt = new PaymentAttempt
        {
            ItemId = IdGenerator.GenerateId(),
            SessionId = session.SessionId,
            ReferenceType = session.ReferenceType,
            ReferenceId = session.ReferenceId,
            ProviderKey = providerKey,
            ObligationId = obligationId,
            ExpectedAmount = amount,
            ExpectedTaxAmount = taxAmount,
            Currency = invoice.Currency,
            State = PaymentAttemptState.Created,
            TaxSnapshot = invoice.TaxSnapshot,
            IsOffSession = offSession,
        };

        // The key is derived from everything that defines the charge, so retrying the same charge collapses at
        // the provider while a genuinely different charge (a changed amount or currency) gets a new key.
        attempt.IdempotencyKey = $"checkout_{session.SessionId}_{obligationId}_{Money.ToMinorUnits(amount + taxAmount, invoice.Currency)}_{invoice.Currency}";

        return attempt;
    }

    // Splits the invoice into the money each obligation is responsible for. Tax is only ever attached to the
    // up-front charge, matching how the tax service folds exclusive tax into the initial payment.
    private static (decimal Amount, decimal TaxAmount) GetObligationAmounts(CheckoutInvoice invoice, string obligationId)
    {
        if (string.Equals(obligationId, CheckoutObligations.OneTime, StringComparison.Ordinal))
        {
            var gross = invoice.InitialPaymentAmount ?? 0m;

            // Balances such as gift cards are already off the gross; the payment provider carries the tax first, and
            // only what they couldn't leave it is theirs.
            var tax = Math.Min(Math.Max(0m, invoice.TaxAmount - invoice.TenderTaxAmount), gross);

            // InitialPaymentAmount already includes the exclusive tax folded in by the tax service, so the
            // taxable base is the remainder. Charging gross + tax again would double-charge the tax.
            return (Money.Round(gross - tax, invoice.Currency), tax);
        }

        var firstCycleAmounts = GetFirstCycleAmounts(invoice);

        return firstCycleAmounts.TryGetValue(obligationId, out var amount)
            ? (amount, 0m)
            : (0m, 0m);
    }

    // Allocates what is actually due for the first cycle across the recurring obligations. The invoice's
    // first recurring amount already has any first-cycle discount taken off, so it is shared out in
    // proportion to each group's full cycle amount, with the last group absorbing the rounding. A group
    // that is deferred by a trial or a delayed start is due nothing now, and so expects nothing now: the
    // attempt is what the provider's confirmation is checked against, and a trial that verifies as zero
    // collected must not be refused for falling short of a charge that was never due.
    private static Dictionary<string, decimal> GetFirstCycleAmounts(CheckoutInvoice invoice)
    {
        var amounts = new Dictionary<string, decimal>(StringComparer.Ordinal);
        var billable = new List<(string ObligationId, decimal CycleAmount)>();

        foreach (var group in invoice.GetRecurringGroups())
        {
            var obligationId = CheckoutObligations.Recurring(group.Key);

            if (CheckoutObligations.GetDeferralDays(group.Value) > 0)
            {
                amounts[obligationId] = 0m;

                continue;
            }

            billable.Add((obligationId, CheckoutObligations.GetCycleAmount(group.Value, invoice.Currency)));
        }

        if (billable.Count == 0)
        {
            return amounts;
        }

        var fullTotal = billable.Sum(entry => entry.CycleAmount);
        var dueTotal = Money.Round(invoice.FirstRecurringPaymentAmount ?? fullTotal, invoice.Currency);
        var allocated = 0m;

        for (var i = 0; i < billable.Count; i++)
        {
            var (obligationId, cycleAmount) = billable[i];

            var share = i == billable.Count - 1 || fullTotal <= 0m
                ? Money.Round(dueTotal - allocated, invoice.Currency)
                : Money.Round(dueTotal * (cycleAmount / fullTotal), invoice.Currency);

            share = Math.Max(0m, Math.Min(share, cycleAmount));
            allocated += share;
            amounts[obligationId] = share;
        }

        return amounts;
    }

    // Adds the request to keep the payment method to what the browser sent. Nothing else changes, so the provider still
    // sees the payment method its own script tokenized.
    private static BeginPaymentOptions WithSavedPaymentMethod(BeginPaymentOptions options)
    {
        var providerData = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var pair in options.ProviderData ?? new Dictionary<string, string>())
        {
            providerData[pair.Key] = pair.Value;
        }

        providerData[CheckoutPaymentDataKeys.SavePaymentMethod] = "true";

        return new BeginPaymentOptions
        {
            ProviderKey = options.ProviderKey,
            ReturnUrl = options.ReturnUrl,
            CancelUrl = options.CancelUrl,
            ProviderData = providerData,
            ClientNetworkKey = options.ClientNetworkKey, ClientNetworkIsProxy = options.ClientNetworkIsProxy,
            IdempotencyKey = options.IdempotencyKey,
        };
    }

    // Refuses a provider that cannot express what the invoice needs, before any money moves. Discovering this
    // after a charge would mean refunding a customer for a configuration mistake.
    //
    // The rule itself lives in CheckoutPaymentMethodSelector, which the payment step also uses to decide which
    // methods to offer. Sharing it is what stops the page from advertising a method this check would reject.
    private static bool TryValidateCapabilities(
        ICheckoutPaymentProvider provider,
        IReadOnlyList<string> obligations,
        bool settlesExistingBalance,
        bool savesPaymentMethod,
        out string error)
    {
        if (CheckoutPaymentMethodSelector.GetEligible([provider], obligations, settlesExistingBalance, savesPaymentMethod).Length > 0)
        {
            error = null;

            return true;
        }

        if (settlesExistingBalance && provider.Capabilities.DefersPayment)
        {
            error = "This balance must be paid now, so the selected payment method can't be used.";

            return false;
        }

        if (savesPaymentMethod && !provider.Capabilities.SupportsSavedPaymentMethods)
        {
            error = "The selected payment method can't keep your card for the later payments.";

            return false;
        }

        var hasOneTime = obligations.Contains(CheckoutObligations.OneTime);
        var hasRecurring = obligations.Any(id => !string.Equals(id, CheckoutObligations.OneTime, StringComparison.Ordinal));

        error = !hasOneTime || !provider.Capabilities.SupportsOneTimePayments
            ? hasRecurring && !provider.Capabilities.SupportsRecurringPayments
                ? "The selected payment method cannot set up a recurring payment."
                : "The selected payment method cannot collect a one-time payment."
            : "The selected payment method cannot collect an up-front amount and a recurring payment together.";

        return false;
    }

    private async Task<CheckoutCompletionResult> CompleteAsync(CheckoutSession session, CheckoutFlow flow, CancellationToken cancellationToken)
    {
        var completingContext = new CheckoutFlowCompletingContext(flow);

        try
        {
            // The commit before completing detaches the session, so a handler that loads it by id (an order event
            // reading what the checkout carried) would get a second copy, and saving this one would then fail.
            // Tracking it again first hands that handler this same instance.
            await _sessionStore.SaveAsync(session, cancellationToken);

            // Completing handlers are invoked directly rather than through the swallow-and-log helper: a
            // handler that cannot fulfill the purchase must stop the checkout from being marked complete.
            foreach (var handler in _handlers)
            {
                await handler.CompletingAsync(completingContext);
            }

            session.Status = CheckoutSessionStatus.Completed;
            session.CompletedUtc = _clock.UtcNow;
            session.ModifiedUtc = _clock.UtcNow;

            await _sessionStore.SaveAsync(session, cancellationToken);

            // Commit the fulfillment writes and the status transition together, inside the lock, so a
            // concurrent completion sees a completed session instead of fulfilling a second time.
            await _session.SaveChangesAsync(cancellationToken);

            CheckoutTelemetry.RecordSessionEnded(CheckoutTelemetry.SessionCompleted, session.CompletedUtc.Value - session.CreatedUtc);
        }
        catch (Exception exception)
        {
            CheckoutTelemetry.RecordFulfillmentDeferred();
            Activity.Current?.SetTag("crestapps.checkout.fulfillment_deferred", true);
            _logger.LogError(exception, "A completing handler failed for checkout '{SessionId}'. The payment is confirmed; the fulfillment is retried by the reconciliation sweep.", session.SessionId);

            // Discarding the transaction throws away every write a completing handler made, which is the
            // point: a half-fulfilled purchase must not be committed. Nothing written to this session after
            // the cancel would persist either, so the checkout is deliberately left as the sweep last saw
            // it, with its confirmed attempts intact, rather than marked failed on a write that would be
            // lost. The customer has paid; refunding them for a fulfillment hiccup would be worse than
            // fulfilling a little later.
            await _session.CancelAsync();

            // The in-memory session was mutated by handlers that have now been rolled back.
            session.Status = CheckoutSessionStatus.PaymentPending;

            return new CheckoutCompletionResult
            {
                Status = CheckoutCompletionStatus.Pending,
                ErrorMessage = "The purchase could not be completed. It will be retried shortly.",
            };
        }

        // Completed handlers run after the transition is durable. A failure here (for example a notification
        // that could not be sent) must not undo a paid, fulfilled checkout, so they are invoked through the
        // swallow-and-log helper.
        await _handlers.InvokeAsync((handler, context) => handler.CompletedAsync(context), new CheckoutFlowCompletedContext(flow), _logger);

        return new CheckoutCompletionResult { Status = CheckoutCompletionStatus.Completed };
    }

    private async Task<CheckoutCompletionResult> FailAsync(CheckoutSession session, CheckoutFlow flow, string errorMessage, CancellationToken cancellationToken)
    {
        session.Status = CheckoutSessionStatus.Failed;
        session.ModifiedUtc = _clock.UtcNow;
        KeepFailure(session, errorMessage, isFinished: false);

        await _sessionStore.SaveAsync(session, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);

        CheckoutTelemetry.RecordSessionEnded(CheckoutTelemetry.SessionFailed, session.ModifiedUtc - session.CreatedUtc);

        await FinishFailureAsync(session, flow, errorMessage);

        return new CheckoutCompletionResult
        {
            Status = CheckoutCompletionStatus.Failed,
            ErrorMessage = errorMessage,
        };
    }

    // Kept on the checkout, so whoever asks how it went after it failed is told why as well.
    private static void KeepFailure(CheckoutSession session, string reason, bool isFinished)
        => session.Put(new CheckoutFailure { Reason = reason, IsFinished = isFinished });

    private static CheckoutCompletionResult Failed(CheckoutSession session, string errorMessage)
    {
        session.Status = CheckoutSessionStatus.Failed;

        return new CheckoutCompletionResult
        {
            Status = CheckoutCompletionStatus.Failed,
            ErrorMessage = errorMessage,
        };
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

            try
            {
                // Refunds go through the durable refund service, never straight to the gateway, so the
                // refund is recorded before it is issued and the gateway's own refund notification
                // correlates to it instead of being quarantined for manual review.
                await _refundService.RequestRefundAsync(
                    new RequestPaymentRefundContext
                    {
                        SessionId = session.SessionId,
                        OriginalTransactionId = attempt.TransactionId,
                        Reason = "The checkout could not be completed, so the settled obligations were returned.",
                    },
                    cancellationToken);

                CheckoutTelemetry.RecordCompensation(attempt.ProviderKey, CheckoutTelemetry.CompensationRefunded);
            }
            catch (Exception exception)
            {
                CheckoutTelemetry.RecordCompensation(attempt.ProviderKey, CheckoutTelemetry.CompensationFailed);

                // The customer's money is at stake, so a failure here is loud: an operator has to resolve it, so it is
                // listed as a payment issue as well as logged.
                _logger.LogError(exception, "Failed to compensate settled obligation '{ObligationId}' of checkout '{SessionId}'. This payment must be refunded manually.", attempt.ObligationId, session.SessionId);

                await _paymentIssues.RecordAsync(new PaymentIssue
                {
                    Kind = PaymentIssueKinds.RefundFailed,
                    Message = "Refund this payment in the payment provider's dashboard: the checkout could not be completed and the automatic refund failed.",
                    Error = exception.Message,
                    ReferenceType = "CheckoutSession",
                    ReferenceId = session.SessionId,
                    ProviderKey = attempt.ProviderKey,
                    ProviderReference = attempt.TransactionId,
                    Amount = attempt.ConfirmedAmount > 0m ? attempt.ConfirmedAmount : attempt.ExpectedAmount,
                    Currency = attempt.Currency,
                }, cancellationToken);
            }
        }
    }

    private static CheckoutFlowStep GetFirstIncompleteStep(CheckoutSession session)
    {
        foreach (var step in session.Steps)
        {
            if (step.Conceal || !step.CollectData)
            {
                continue;
            }

            if (!session.SavedSteps.ContainsKey(step.Key))
            {
                return step;
            }
        }

        return null;
    }

    // What the handlers let go of, such as an order and the stock it held, is committed on its own. When it can't be,
    // for example because the same stock changed at the same moment, it is rolled back and left to the sweeps that
    // close abandoned orders and expired holds; the checkout itself is already closed.
    private async Task CommitHandlerWorkAsync(CheckoutSession session, CancellationToken cancellationToken)
    {
        try
        {
            await _session.SaveChangesAsync(cancellationToken);
        }
        catch (global::YesSql.ConcurrencyException exception)
        {
            await _session.CancelAsync();

            _logger.LogWarning(exception, "What checkout '{SessionId}' held couldn't be let go right away; the sweeps will finish it.", session.SessionId);
        }
    }

    private static bool IsTerminal(CheckoutSessionStatus status)
        => status is CheckoutSessionStatus.Completed
            or CheckoutSessionStatus.Failed
            or CheckoutSessionStatus.Canceled
            or CheckoutSessionStatus.Expired;
}
