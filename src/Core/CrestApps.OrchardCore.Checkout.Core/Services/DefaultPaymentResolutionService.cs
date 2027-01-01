using System.Globalization;
using System.Runtime.ExceptionServices;
using CrestApps.OrchardCore.Checkout.Core.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Checkout.Core.Services;

/// <summary>
/// The default <see cref="IPaymentResolutionService"/>. A payment that cleared or failed goes through the checkout engine,
/// which asks the provider and settles or fails the checkout as it does for any other payment. A return is written on the
/// attempt first and posted afterwards, and stays marked as waiting until everything that follows it went through.
/// </summary>
public sealed class DefaultPaymentResolutionService : IPaymentResolutionService
{
    private const string ReturnLockPrefix = "Checkout:PaymentReturn:";

    // Kept on the attempt beside the issue kinds: the same kind may have been recorded for it earlier, for another reason.
    private const string ClearedAfterEndedKey = "ClearedAfterEnded";

    private const int ReturnsPerPage = 50;

    // How far back the sweep looks for a return that couldn't be posted.
    private static readonly TimeSpan _returnSearchWindow = TimeSpan.FromDays(30);

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(2);

    private readonly IPaymentAttemptStore _attemptStore;
    private readonly ICheckoutEngine _engine;
    private readonly ICheckoutPaymentProviderResolver _providerResolver;
    private readonly ICheckoutSessionStore _sessionStore;
    private readonly IPaymentRefundStore _refundStore;
    private readonly IDistributedLock _distributedLock;
    private readonly ISession _session;
    private readonly IClock _clock;
    private readonly PaymentResolutionOptions _options;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultPaymentResolutionService"/> class.
    /// </summary>
    /// <param name="attemptStore">The payment attempts.</param>
    /// <param name="engine">The checkout engine that settles or fails a checkout.</param>
    /// <param name="providerResolver">Resolves the provider of an attempt.</param>
    /// <param name="sessionStore">The checkout sessions.</param>
    /// <param name="refundStore">The refunds, read to say what of a returned payment was refunded before.</param>
    /// <param name="distributedLock">The lock a return is posted under.</param>
    /// <param name="session">The tenant YesSql session.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="options">How long a payment may stay without an outcome.</param>
    /// <param name="serviceProvider">The service provider the payment events and the scheduled charges are resolved from when
    /// they are needed, because they depend on the checkout themselves.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public DefaultPaymentResolutionService(
        IPaymentAttemptStore attemptStore,
        ICheckoutEngine engine,
        ICheckoutPaymentProviderResolver providerResolver,
        ICheckoutSessionStore sessionStore,
        IPaymentRefundStore refundStore,
        IDistributedLock distributedLock,
        ISession session,
        IClock clock,
        IOptions<PaymentResolutionOptions> options,
        IServiceProvider serviceProvider,
        ILogger<DefaultPaymentResolutionService> logger,
        IStringLocalizer<DefaultPaymentResolutionService> stringLocalizer)
    {
        _attemptStore = attemptStore;
        _engine = engine;
        _providerResolver = providerResolver;
        _sessionStore = sessionStore;
        _refundStore = refundStore;
        _distributedLock = distributedLock;
        _session = session;
        _clock = clock;
        _options = options.Value;
        _serviceProvider = serviceProvider;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<PaymentResolutionResult> ClearedAsync(PaymentResolutionContext payment, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(payment);

        var attempt = await FindAsync(payment, cancellationToken);

        if (attempt is null)
        {
            return Result(PaymentResolutionStatus.NotFound, null);
        }

        switch (attempt.State)
        {
            case PaymentAttemptState.Returned:
                // The notice that it cleared came after the one that it was returned: the return is what is true.
                return Result(PaymentResolutionStatus.Ignored, attempt);

            case PaymentAttemptState.Failed:
            case PaymentAttemptState.Canceled:
                // The debt may have been charged again since, so no code can say what this money is for.
                await RecordClearedAfterEndAsync(attempt, cancellationToken);

                return Result(PaymentResolutionStatus.Ignored, attempt);
        }

        var before = attempt.State;

        await CheckAsync(attempt.SessionId, cancellationToken);

        var state = (await _attemptStore.FindByIdAsync(attempt.ItemId, cancellationToken))?.State;

        return state switch
        {
            PaymentAttemptState.Succeeded => Result(before == PaymentAttemptState.Succeeded ? PaymentResolutionStatus.AlreadyApplied : PaymentResolutionStatus.Applied, attempt),
            PaymentAttemptState.Returned => Result(PaymentResolutionStatus.Ignored, attempt),
            _ => Result(PaymentResolutionStatus.TryAgain, attempt),
        };
    }

    /// <inheritdoc/>
    public async Task<PaymentResolutionResult> FailedAsync(PaymentResolutionContext payment, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(payment);

        var attempt = await FindAsync(payment, cancellationToken);

        if (attempt is null)
        {
            return Result(PaymentResolutionStatus.NotFound, null);
        }

        if (attempt.State == PaymentAttemptState.Returned)
        {
            return Result(PaymentResolutionStatus.AlreadyApplied, attempt);
        }

        if (attempt.State == PaymentAttemptState.Succeeded)
        {
            // It had cleared, so failing now means the bank took the money back, unless this notice is an old one: the
            // provider's own record decides.
            return await IsFailedAtProviderAsync(attempt, cancellationToken)
                ? await ReturnedAsync(payment, cancellationToken)
                : Result(PaymentResolutionStatus.Ignored, attempt);
        }

        if (attempt.State is PaymentAttemptState.Failed or PaymentAttemptState.Canceled)
        {
            // Failed before; the scheduled charge may still be waiting to hear of it.
            await ResumeChargeAsync(attempt, cancellationToken);

            return Result(PaymentResolutionStatus.AlreadyApplied, attempt);
        }

        await CheckAsync(attempt.SessionId, cancellationToken);

        var state = (await _attemptStore.FindByIdAsync(attempt.ItemId, cancellationToken))?.State;

        return Result(state is PaymentAttemptState.Failed or PaymentAttemptState.Canceled ? PaymentResolutionStatus.Applied : PaymentResolutionStatus.TryAgain, attempt);
    }

    /// <inheritdoc/>
    public async Task<PaymentResolutionResult> ReturnedAsync(PaymentResolutionContext payment, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(payment);

        var attempt = await FindAsync(payment, cancellationToken);

        if (attempt is null)
        {
            return Result(PaymentResolutionStatus.NotFound, null);
        }

        if (attempt.IsOpen())
        {
            // The return came before the checkout heard that the payment cleared. It is settled or failed first, as the
            // provider says; one that failed was never recorded as paid, so there is nothing to take back. That is done in a
            // scope of its own, because a completion that is rolled back leaves its scope saving nothing any more, and the
            // return has to be saved all the same: the sweep would complete the checkout later with money that is gone. What
            // this scope has changed so far is saved first, as completing here would, so neither waits for the other.
            await _session.SaveChangesAsync(cancellationToken);
            await CheckoutScopes.RunAsync(
                _serviceProvider,
                services => services.GetRequiredService<IPaymentResolutionService>().CheckAsync(attempt.SessionId, cancellationToken));
        }

        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(ReturnLockPrefix + attempt.ItemId, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return Result(PaymentResolutionStatus.TryAgain, attempt);
        }

        await using var _ = locker;

        // Read again under the lock: the copy this scope holds may be from before another process posted the return.
        attempt = await _attemptStore.ReloadAsync(attempt.ItemId, cancellationToken);

        switch (attempt?.State)
        {
            case PaymentAttemptState.Succeeded:
                break;

            case PaymentAttemptState.Returned:
                if (attempt.ReturnPostedUtc is null)
                {
                    await PostReturnAsync(attempt, cancellationToken);
                }

                return Result(PaymentResolutionStatus.AlreadyApplied, attempt);

            case PaymentAttemptState.Failed:
            case PaymentAttemptState.Canceled:
                return Result(PaymentResolutionStatus.AlreadyApplied, attempt);

            default:
                return Result(PaymentResolutionStatus.TryAgain, attempt);
        }

        attempt.State = PaymentAttemptState.Returned;
        attempt.ReturnedUtc = payment.OccurredUtc ?? _clock.UtcNow;
        attempt.ReturnCode = payment.ReasonCode?.Trim();
        attempt.FailureReason = string.IsNullOrWhiteSpace(payment.Reason) ? S["The payer's bank returned the payment."].Value : payment.Reason.Trim();
        attempt.FailureKind = payment.FailureKind;

        // Saved first: from here on the money counts as gone, it can't be refunded any more, and a process that stops is
        // finished by the sweep. A concurrency conflict is thrown to the caller, whose provider reports the return again.
        await _attemptStore.UpdateAsync(attempt, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);

        // A scope the caller had rolled back before saves nothing and doesn't say so. The return is reported again then, and
        // nobody is told of one that isn't stored.
        if (!await IsReturnStoredAsync(attempt.ItemId, cancellationToken))
        {
            return Result(PaymentResolutionStatus.TryAgain, attempt);
        }

        await PostReturnAsync(attempt, cancellationToken);

        return Result(PaymentResolutionStatus.Applied, attempt);
    }

    /// <inheritdoc/>
    public async Task<CheckoutCompletionResult> CheckAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(sessionId);

        var result = await _engine.TryCompleteAsync(sessionId, cancellationToken);

        // The payment cleared and what was bought couldn't be delivered, so the engine rolled the completion back. This scope
        // saves nothing any more: going on would tell the payer of a payment that isn't recorded, with every run again. The
        // sweep completes the checkout later, or the hourly charge sweep records the payment.
        if (result.Status == CheckoutCompletionStatus.Pending && !string.IsNullOrEmpty(result.ErrorMessage))
        {
            return result;
        }

        // What the handlers of a completed checkout wrote, such as the payment on its transaction, waits for the next save, and
        // no later run completes the checkout again. So it is saved before anything that follows can fail or is canceled.
        if (result.Status == CheckoutCompletionStatus.Completed)
        {
            await _session.SaveChangesAsync(CancellationToken.None);
        }

        var attempts = (await _attemptStore.GetBySessionAsync(sessionId, cancellationToken) ?? []).ToArray();

        foreach (var attempt in attempts)
        {
            if (attempt.IsInFlight())
            {
                await ReportUnresolvedAsync(attempt, cancellationToken);
            }
            else if (attempt.IsOffSession)
            {
                await ResumeChargeAsync(attempt, cancellationToken);
            }
        }

        return result;
    }

    /// <inheritdoc/>
    public async Task<int> PostWaitingReturnsAsync(CancellationToken cancellationToken = default)
    {
        var posted = 0;

        var waiting = await CheckoutScopes.RunAsync(
            _serviceProvider,
            services => FindWaitingReturnsAsync(services.GetRequiredService<IPaymentAttemptStore>(), cancellationToken));

        foreach (var attemptId in waiting)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            try
            {
                // Each in a scope of its own, so one that can't be saved keeps none of the others from being posted.
                var result = await CheckoutScopes.RunAsync(
                    _serviceProvider,
                    services => services.GetRequiredService<IPaymentResolutionService>().ReturnedAsync(new PaymentResolutionContext { PaymentAttemptId = attemptId }, cancellationToken));

                // One that is being posted by someone else just now still waits, so the next sweep finds it again.
                if (result.IsHandled)
                {
                    posted++;
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError(exception, "The return of payment attempt '{AttemptId}' could not be posted. The next sweep tries again.", attemptId);
            }
        }

        return posted;
    }

    // Read in a scope of its own, which sees only what is stored.
    private Task<bool> IsReturnStoredAsync(string attemptId, CancellationToken cancellationToken)
        => CheckoutScopes.RunAsync(
            _serviceProvider,
            async services => (await services.GetRequiredService<IPaymentAttemptStore>().FindByIdAsync(attemptId, cancellationToken))?.State == PaymentAttemptState.Returned);

    // The latest changed come first, so the search ends at the returns that were all posted long ago.
    private async Task<List<string>> FindWaitingReturnsAsync(IPaymentAttemptStore attemptStore, CancellationToken cancellationToken)
    {
        var waiting = new List<string>();
        var oldestUtc = _clock.UtcNow - _returnSearchWindow;

        for (var page = 1; ; page++)
        {
            var returned = (await attemptStore.PageAsync(page, ReturnsPerPage, new PaymentAttemptQuery { State = PaymentAttemptState.Returned }, cancellationToken))?.Entries?.ToArray() ?? [];

            waiting.AddRange(returned.Where(attempt => attempt.ReturnPostedUtc is null).Select(attempt => attempt.ItemId));

            if (returned.Length < ReturnsPerPage || returned[^1].UpdatedUtc < oldestUtc)
            {
                return waiting;
            }
        }
    }

    // Tells everything the return concerns, then notes that it is done. Every handler is told even when one fails, and the
    // failure is thrown afterwards, so the provider or the sweep brings the return back.
    private async Task PostReturnAsync(PaymentAttempt attempt, CancellationToken cancellationToken)
    {
        var refunded = await GetRefundedAsync(attempt, cancellationToken);

        await RecordReturnIssueAsync(attempt, refunded, cancellationToken);

        var context = new PaymentReturnedContext
        {
            GatewayId = attempt.ProviderKey,
            GatewayMode = attempt.GatewayMode,
            OriginalTransactionId = attempt.TransactionId,
            PaymentAttemptId = attempt.ItemId,
            CheckoutSessionId = attempt.SessionId,
            Amount = attempt.ConfirmedAmount + attempt.ConfirmedTaxAmount,
            RefundedAmount = refunded,
            Currency = attempt.Currency,
            FailureKind = attempt.FailureKind,
            ReasonCode = attempt.ReturnCode,
            Reason = attempt.FailureReason,
            ReturnedUtc = attempt.ReturnedUtc ?? _clock.UtcNow,
        };

        Exception failure = null;

        foreach (var handler in _serviceProvider.GetServices<IPaymentEvent>())
        {
            try
            {
                await handler.PaymentReturnedAsync(context, cancellationToken);
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "The payment event handler '{Handler}' failed on the return of payment attempt '{AttemptId}'.", handler.GetType().Name, attempt.ItemId);

                // A conflict is what a provider's webhook retries on, so it is the one thrown when there are several.
                failure = failure is ConcurrencyException || exception is not ConcurrencyException ? failure ?? exception : exception;
            }
        }

        if (failure is not null)
        {
            ExceptionDispatchInfo.Throw(failure);
        }

        attempt = await _attemptStore.FindByIdAsync(attempt.ItemId, cancellationToken) ?? attempt;
        attempt.ReturnPostedUtc = _clock.UtcNow;

        await _attemptStore.UpdateAsync(attempt, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);
    }

    // A person hears of every return, once: the debt is owed again and nobody else will ask for it.
    private async Task RecordReturnIssueAsync(PaymentAttempt attempt, decimal refunded, CancellationToken cancellationToken)
    {
        if (attempt.ReportedIssues?.Contains(PaymentIssueKinds.PaymentReturned) == true)
        {
            return;
        }

        var amount = attempt.ConfirmedAmount + attempt.ConfirmedTaxAmount;
        var message = S["The payer's bank returned a payment after it had cleared, so what it paid is owed again."].Value;

        if (refunded > 0m)
        {
            message += S[" {0} {1} of it had been refunded before, so the payer was given that part twice. It is part of what is owed again. If the refund had closed the balance, ask the payer for it.", refunded.ToString("0.00##", CultureInfo.CurrentCulture), attempt.Currency].Value;
        }

        if (string.Equals(attempt.FailureKind, PaymentFailureKinds.MethodInvalid, StringComparison.Ordinal) ||
            string.Equals(attempt.FailureKind, PaymentFailureKinds.AuthorizationRevoked, StringComparison.Ordinal))
        {
            message += S[" The payment method can't be charged again: ask the payer for a new one."].Value;
        }

        var (referenceType, referenceId) = GetReference(attempt);

        await ReportAsync(attempt, PaymentIssueKinds.PaymentReturned, new PaymentIssue
        {
            Kind = PaymentIssueKinds.PaymentReturned,
            Message = message,
            Error = string.IsNullOrEmpty(attempt.ReturnCode) ? attempt.FailureReason : $"{attempt.ReturnCode}: {attempt.FailureReason}",
            ReferenceType = referenceType,
            ReferenceId = referenceId,
            ProviderKey = attempt.ProviderKey,
            ProviderReference = attempt.TransactionId ?? attempt.ProviderReference,
            Amount = amount,
            Currency = attempt.Currency,
            CreatedUtc = _clock.UtcNow,
        }, cancellationToken);
    }

    // A payment nobody can say the outcome of is not left waiting in silence: after a while a person is asked to look it up.
    private async Task ReportUnresolvedAsync(PaymentAttempt attempt, CancellationToken cancellationToken)
    {
        var since = attempt.SettlingUtc ?? attempt.CreatedUtc;
        var settlingAfter = attempt.ProviderKey is { } key && _options.SettlingAfterByProvider.TryGetValue(key, out var ownLimit) ? ownLimit : _options.SettlingAfter;
        var limit = attempt.SettlingUtc.HasValue ? settlingAfter : _options.UnansweredAfter;

        if (since == default || _clock.UtcNow - since < limit)
        {
            return;
        }

        var (referenceType, referenceId) = GetReference(attempt);

        await ReportAsync(attempt, PaymentIssueKinds.PaymentUnresolved, new PaymentIssue
        {
            Kind = PaymentIssueKinds.PaymentUnresolved,
            Message = S["The payment provider hasn't said whether it took this payment. Look it up in the provider's dashboard. Nothing else is charged for this balance meanwhile. If the money wasn't taken, choose 'Not taken' on the transaction, so it can be paid again."].Value,
            Error = attempt.FailureReason,
            ReferenceType = referenceType,
            ReferenceId = referenceId,
            ProviderKey = attempt.ProviderKey,
            ProviderReference = attempt.ProviderReference ?? attempt.IdempotencyKey,
            Amount = attempt.ExpectedAmount + attempt.ExpectedTaxAmount,
            Currency = attempt.Currency,
            CreatedUtc = _clock.UtcNow,
        }, cancellationToken);
    }

    private async Task RecordClearedAfterEndAsync(PaymentAttempt attempt, CancellationToken cancellationToken)
    {
        _logger.LogError("Payment attempt '{AttemptId}' cleared after it was recorded as {State}. The money must be recorded or given back by hand.", attempt.ItemId, attempt.State);

        var (referenceType, referenceId) = GetReference(attempt);

        await ReportAsync(attempt, ClearedAfterEndedKey, new PaymentIssue
        {
            Kind = PaymentIssueKinds.PaymentUnresolved,
            Message = S["The payment provider says this payment cleared, after it had been recorded as failed or canceled. Check whether the balance was paid another way since, then record this payment by hand or refund it in the provider's dashboard."].Value,
            Error = attempt.FailureReason,
            ReferenceType = referenceType,
            ReferenceId = referenceId,
            ProviderKey = attempt.ProviderKey,
            ProviderReference = attempt.TransactionId ?? attempt.ProviderReference,
            Amount = attempt.ExpectedAmount + attempt.ExpectedTaxAmount,
            Currency = attempt.Currency,
            CreatedUtc = _clock.UtcNow,
        }, cancellationToken);
    }

    // Records an issue for the attempt once. The recorder never throws; when it couldn't keep the issue, the next look at
    // the attempt tries again.
    private async Task ReportAsync(PaymentAttempt attempt, string key, PaymentIssue issue, CancellationToken cancellationToken)
    {
        if (attempt.ReportedIssues?.Contains(key) == true ||
            _serviceProvider.GetService<IPaymentIssueRecorder>() is not { } recorder ||
            !await recorder.RecordAsync(issue, cancellationToken))
        {
            return;
        }

        for (var tries = 1; ; tries++)
        {
            attempt.ReportedIssues = [.. attempt.ReportedIssues ?? [], key];

            try
            {
                await _attemptStore.UpdateAsync(attempt, cancellationToken);
                await _session.SaveChangesAsync(cancellationToken);

                return;
            }
            catch (ConcurrencyException) when (tries == 1)
            {
                // It got its outcome at the same moment. The issue is noted on that copy, so it isn't recorded again.
                if (await _attemptStore.ReloadAsync(attempt.ItemId, cancellationToken) is not { } current ||
                    current.ReportedIssues?.Contains(key) == true)
                {
                    return;
                }

                attempt = current;
            }
        }
    }

    private async Task<decimal> GetRefundedAsync(PaymentAttempt attempt, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(attempt.TransactionId))
        {
            return 0m;
        }

        // A refund still on its way counts: the payer gets it as well as the returned money.
        return (await _refundStore.GetByOriginalTransactionAsync(attempt.TransactionId, cancellationToken) ?? [])
            .Where(refund => refund.Status is not (RefundStatus.Failed or RefundStatus.Canceled))
            .Sum(refund => refund.RefundGrossAmount);
    }

    // A scheduled charge that waited for this attempt goes on. It fails loudly: the money's outcome is saved, and the
    // hourly charge sweep reads it again when this didn't work.
    private async Task ResumeChargeAsync(PaymentAttempt attempt, CancellationToken cancellationToken)
    {
        if (!attempt.IsOffSession ||
            !string.Equals(attempt.ReferenceType, TransactionsConstants.ReferenceTypes.Transaction, StringComparison.OrdinalIgnoreCase) ||
            string.IsNullOrEmpty(attempt.ReferenceId) ||
            _serviceProvider.GetService<ISavedPaymentMethodChargeService>() is not { } charges)
        {
            return;
        }

        await charges.ResolveAsync(attempt.ReferenceId, attempt.ItemId, cancellationToken);
    }

    private async Task<bool> IsFailedAtProviderAsync(PaymentAttempt attempt, CancellationToken cancellationToken)
    {
        if (_providerResolver.GetProvider(attempt.ProviderKey) is not { } provider)
        {
            return false;
        }

        var checkout = await _sessionStore.GetAsync(attempt.SessionId, cancellationToken);
        var verification = await provider.VerifyAsync(new VerifyPaymentContext { Session = checkout, Attempt = attempt }, cancellationToken);

        return verification?.Status == PaymentStatus.Failed;
    }

    private async Task<PaymentAttempt> FindAsync(PaymentResolutionContext payment, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(payment.PaymentAttemptId))
        {
            var attempt = await _attemptStore.FindByIdAsync(payment.PaymentAttemptId, cancellationToken);

            // One provider never reports on another's payment.
            return attempt is null || string.IsNullOrEmpty(payment.ProviderKey) || string.Equals(attempt.ProviderKey, payment.ProviderKey, StringComparison.OrdinalIgnoreCase)
                ? attempt
                : null;
        }

        if (string.IsNullOrEmpty(payment.ProviderKey) || string.IsNullOrEmpty(payment.ProviderReference))
        {
            return null;
        }

        var found = await _attemptStore.PageAsync(1, 1, new PaymentAttemptQuery
        {
            ProviderKey = payment.ProviderKey,
            ProviderReference = payment.ProviderReference,
        }, cancellationToken);

        return found.Entries.FirstOrDefault();
    }

    // What the payment pays; the checkout itself when it pays several things.
    private static (string Type, string Id) GetReference(PaymentAttempt attempt)
        => string.IsNullOrEmpty(attempt.ReferenceId)
            ? ("CheckoutSession", attempt.SessionId)
            : (attempt.ReferenceType, attempt.ReferenceId);

    private static PaymentResolutionResult Result(PaymentResolutionStatus status, PaymentAttempt attempt)
        => new()
        {
            Status = status,
            PaymentAttemptId = attempt?.ItemId,
        };
}
