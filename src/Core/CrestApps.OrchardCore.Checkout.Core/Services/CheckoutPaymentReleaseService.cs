using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Payments.Models;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.Logging;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Checkout.Core.Services;

/// <inheritdoc/>
public sealed class CheckoutPaymentReleaseService : ICheckoutPaymentReleaseService
{
    private const string Reason = "The checkout changed before this payment was finished.";

    // From the moment a provider is asked to cancel a payment, what became of it is saved, also when the buyer closed the page
    // and their request ended: nothing else says that the payment is canceled there.
    private static readonly CancellationToken _always = CancellationToken.None;

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(2);

    private readonly ICheckoutSessionStore _sessionStore;
    private readonly IPaymentAttemptStore _attemptStore;
    private readonly ICheckoutPaymentProviderResolver _providerResolver;
    private readonly IDistributedLock _distributedLock;
    private readonly ISession _session;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="CheckoutPaymentReleaseService"/> class.
    /// </summary>
    /// <param name="sessionStore">The checkout session store.</param>
    /// <param name="attemptStore">The payment attempt ledger.</param>
    /// <param name="providerResolver">The payment provider resolver.</param>
    /// <param name="distributedLock">The lock the checkout engine also takes for the session.</param>
    /// <param name="session">The YesSql session, committed while the lock is held.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    public CheckoutPaymentReleaseService(
        ICheckoutSessionStore sessionStore,
        IPaymentAttemptStore attemptStore,
        ICheckoutPaymentProviderResolver providerResolver,
        IDistributedLock distributedLock,
        ISession session,
        IClock clock,
        ILogger<CheckoutPaymentReleaseService> logger)
    {
        _sessionStore = sessionStore;
        _attemptStore = attemptStore;
        _providerResolver = providerResolver;
        _distributedLock = distributedLock;
        _session = session;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<CheckoutPaymentReleaseResult> ReleaseAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(sessionId);

        if (!(await _attemptStore.GetBySessionAsync(sessionId, cancellationToken)).Any(IsLive))
        {
            return CheckoutPaymentReleaseResult.Released;
        }

        await using var edit = await BeginEditAsync(sessionId, cancellationToken);

        if (edit.Result == CheckoutPaymentReleaseResult.Released &&
            await edit.ReleaseAsync(cancellationToken) == CheckoutPaymentReleaseResult.Released)
        {
            await edit.CommitAsync(_always);
        }

        return edit.Result;
    }

    /// <inheritdoc/>
    public async Task<ICheckoutPaymentEdit> BeginEditAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(sessionId);

        // The same lock the engine takes to begin or complete a payment, so a payment can't be begun or settled while it
        // is being set aside, nor begun for the old total before the edit is saved.
        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(CheckoutConstants.SessionLockPrefix + sessionId, _lockTimeout, _lockExpiration);

        return locked
            ? new Edit(this, sessionId, locker, CheckoutPaymentReleaseResult.Released)
            : new Edit(this, sessionId, locker: null, CheckoutPaymentReleaseResult.PaymentInProgress);
    }

    /// <inheritdoc/>
    public async Task<ICheckoutPaymentEdit> BeginOwnedEditAsync(string sessionId, Func<CancellationToken, Task<CheckoutSession>> findOwned, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(sessionId);
        ArgumentNullException.ThrowIfNull(findOwned);

        if (await findOwned(cancellationToken) is not { } unlocked)
        {
            return null;
        }

        var edit = (Edit)await BeginEditAsync(sessionId, cancellationToken);

        // The copy read before the lock is forgotten, so the read under it loads what is stored now.
        _session.Detach(unlocked);
        edit.Session = await findOwned(cancellationToken);

        if (edit.Session is null)
        {
            await edit.DisposeAsync();

            return null;
        }

        return edit;
    }

    // Sets aside the live payments while the caller holds the session's lock. What was set aside is committed by the
    // caller, before the edit or with it; when a payment stands, the edit saves nothing, so what was canceled before it is
    // committed now. A release that went through is not committed here: YesSql forgets what it loaded when it commits, so
    // the caller has to know it must read the checkout again.
    private async Task<(CheckoutPaymentReleaseResult Result, bool SetAside)> ReleaseLiveAsync(string sessionId, CancellationToken cancellationToken)
    {
        var session = await _sessionStore.GetAsync(sessionId, cancellationToken);
        var setAside = false;

        foreach (var attempt in (await _attemptStore.GetBySessionAsync(sessionId, cancellationToken)).Where(IsLive))
        {
            var result = await ReleaseAttemptAsync(session, attempt, cancellationToken);

            if (result != CheckoutPaymentReleaseResult.Released)
            {
                await _session.SaveChangesAsync(cancellationToken);

                return (result, false);
            }

            // One payment is canceled at its provider now, so the rest is seen through.
            setAside = true;
            cancellationToken = _always;
        }

        return (CheckoutPaymentReleaseResult.Released, setAside);
    }

    private static bool IsLive(PaymentAttempt attempt)
        => attempt.State is PaymentAttemptState.Created or PaymentAttemptState.Pending && !attempt.IsSuperseded;

    // A payment the provider says is taken is never dropped, and one the provider won't cancel (it is processing) is left
    // to finish; either refuses the edit. Otherwise it is canceled at the provider and superseded.
    private async Task<CheckoutPaymentReleaseResult> ReleaseAttemptAsync(CheckoutSession session, PaymentAttempt attempt, CancellationToken cancellationToken)
    {
        // A payment that may be taken without anyone doing anything more is never set aside.
        if (attempt.IsInFlight())
        {
            return CheckoutPaymentReleaseResult.PaymentInProgress;
        }

        if (_providerResolver.GetProvider(attempt.ProviderKey) is not { } provider)
        {
            // Turned off or uninstalled, so the payment can be neither checked nor canceled, and the page it was begun on may
            // still take the money. One that never reached its provider holds nothing there.
            if (DefaultCheckoutEngine.ReachedProvider(attempt))
            {
                return CheckoutPaymentReleaseResult.ProviderUnavailable;
            }

            if (DefaultCheckoutEngine.MayHaveReachedProvider(attempt, _clock.UtcNow))
            {
                return CheckoutPaymentReleaseResult.PaymentInProgress;
            }

            await SetAsideAsync(attempt);

            return CheckoutPaymentReleaseResult.Released;
        }

        try
        {
            // A provider that defers payment (Pay Later, a bank transfer, cash on delivery) says "succeeded" as soon as it is
            // begun, though no money moved; asking it would refuse every edit after such a begin, for good. It is set aside.
            if (!string.IsNullOrEmpty(attempt.ProviderReference) && provider.Capabilities?.DefersPayment != true)
            {
                var verification = await provider.VerifyAsync(new VerifyPaymentContext { Session = session, Attempt = attempt }, cancellationToken);

                if (verification.Status is PaymentStatus.Succeeded or PaymentStatus.Processing)
                {
                    return CheckoutPaymentReleaseResult.PaymentInProgress;
                }
            }

            // Never refunds: a payment the buyer finished between the check above and this cancel, or one still Created
            // whose answer never arrived, stands, and the provider's refusal leaves the edit refused.
            var canceled = await provider.CancelAsync(new CancelPaymentContext { Session = session, Attempt = attempt, Reason = Reason, VoidOnly = true }, _always);

            if (!canceled.Succeeded)
            {
                return CheckoutPaymentReleaseResult.PaymentInProgress;
            }
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested || exception is not OperationCanceledException)
        {
            // A provider that timed out ends up here too: only a request that ended is let through.
            _logger.LogWarning(exception, "Attempt '{AttemptId}' of checkout '{SessionId}' could not be set aside before the checkout was edited.", attempt.ItemId, attempt.SessionId);

            return CheckoutPaymentReleaseResult.PaymentInProgress;
        }

        await SetAsideAsync(attempt);

        return CheckoutPaymentReleaseResult.Released;
    }

    private async Task SetAsideAsync(PaymentAttempt attempt)
    {
        attempt.State = PaymentAttemptState.Canceled;
        attempt.IsSuperseded = true;
        attempt.FailureReason = Reason;

        await _attemptStore.UpdateAsync(attempt, _always);
    }

    private sealed class Edit : ICheckoutPaymentEdit
    {
        private readonly CheckoutPaymentReleaseService _service;
        private readonly string _sessionId;
        private ILocker _locker;
        private bool _hasRelease;

        public Edit(CheckoutPaymentReleaseService service, string sessionId, ILocker locker, CheckoutPaymentReleaseResult result)
        {
            _service = service;
            _sessionId = sessionId;
            _locker = locker;
            Result = result;
        }

        public CheckoutPaymentReleaseResult Result { get; private set; }

        public CheckoutSession Session { get; set; }

        public async Task<CheckoutPaymentReleaseResult> ReleaseAsync(CancellationToken cancellationToken = default)
        {
            if (_locker is null)
            {
                return Result = CheckoutPaymentReleaseResult.PaymentInProgress;
            }

            (Result, _hasRelease) = await _service.ReleaseLiveAsync(_sessionId, cancellationToken);

            // A payment that stands ends the edit: nothing is changed, and the lock is let go at once.
            if (Result != CheckoutPaymentReleaseResult.Released)
            {
                await DisposeAsync();
            }

            return Result;
        }

        public async Task<bool> SaveReleaseAsync(CancellationToken cancellationToken = default)
        {
            if (_locker is null)
            {
                throw new InvalidOperationException("The checkout's edit was refused or is over; there is no release to save.");
            }

            if (!_hasRelease)
            {
                return false;
            }

            await _service._session.SaveChangesAsync(_always);
            _hasRelease = false;

            return true;
        }

        public async Task CommitAsync(CancellationToken cancellationToken = default)
        {
            if (_locker is null)
            {
                throw new InvalidOperationException("The checkout's edit was refused or is over; it can't be committed.");
            }

            await _service._session.SaveChangesAsync(cancellationToken);
            await DisposeAsync();
        }

        public async ValueTask DisposeAsync()
        {
            if (_locker is { } locker)
            {
                _locker = null;
                await locker.DisposeAsync();
            }
        }
    }
}
