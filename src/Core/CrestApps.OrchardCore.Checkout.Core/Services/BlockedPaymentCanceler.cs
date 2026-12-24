using CrestApps.OrchardCore.Checkout.Core.Handlers;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.Logging;
using OrchardCore.Locking.Distributed;
using YesSql;

namespace CrestApps.OrchardCore.Checkout.Core.Services;

/// <summary>
/// Cancels the live card payments of one checkout whose network, customer or agent platform the card-testing protection
/// blocked, so a client secret opened before the block takes no more cards. It runs in a scope of its own (see
/// <see cref="IPaymentFollowUpScheduler"/>), takes the checkout's lock briefly and skips a checkout that is busy: that
/// checkout's own next decline, or the reconciliation sweep, catches it. What it cancels is committed while the lock is held.
/// </summary>
public sealed class BlockedPaymentCanceler
{
    /// <summary>
    /// The reason the canceled payments are failed with.
    /// </summary>
    public const string Reason = "Too many cards were declined from the network, by the customer or through the agent platform that began this payment.";

    /// <summary>
    /// How long the checkout's lock is waited for before the checkout is skipped.
    /// </summary>
    public static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(1);

    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(2);

    private readonly ICheckoutSessionStore _sessionStore;
    private readonly IPaymentAttemptStore _attemptStore;
    private readonly ICheckoutPaymentProviderResolver _providerResolver;
    private readonly IDistributedLock _distributedLock;
    private readonly ISession _session;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="BlockedPaymentCanceler"/> class.
    /// </summary>
    public BlockedPaymentCanceler(
        ICheckoutSessionStore sessionStore,
        IPaymentAttemptStore attemptStore,
        ICheckoutPaymentProviderResolver providerResolver,
        IDistributedLock distributedLock,
        ISession session,
        ILogger<BlockedPaymentCanceler> logger)
    {
        _sessionStore = sessionStore;
        _attemptStore = attemptStore;
        _providerResolver = providerResolver;
        _distributedLock = distributedLock;
        _session = session;
        _logger = logger;
    }

    /// <summary>
    /// Cancels the live card payments of a checkout, except one, and commits them while the checkout's lock is held. A
    /// charge the server made without the payer, and a payment of a provider that takes no card online, are left alone.
    /// The provider cancels only a payment that took nothing.
    /// </summary>
    /// <param name="sessionId">The checkout.</param>
    /// <param name="skipAttemptId">The payment not to cancel, such as the one whose decline found the block.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public async Task CancelLivePaymentsAsync(string sessionId, string skipAttemptId, CancellationToken cancellationToken = default)
    {
        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(CheckoutConstants.SessionLockPrefix + sessionId, LockTimeout, _lockExpiration);

        if (!locked)
        {
            _logger.LogInformation("The live payments of a checkout whose payer was blocked were left to its next decline: the checkout was busy.");

            return;
        }

        await using (locker)
        {
            var sessions = await _sessionStore.GetManyAsync([sessionId], cancellationToken);

            if (sessions.Count == 0)
            {
                return;
            }

            var canceled = false;

            foreach (var attempt in await _attemptStore.GetBySessionAsync(sessionId, cancellationToken))
            {
                if (string.Equals(attempt.ItemId, skipAttemptId, StringComparison.Ordinal) ||
                    attempt.IsOffSession ||
                    !CardDeclinePaymentEventHandler.IsLive(attempt, attempt.ProviderReference) ||
                    _providerResolver.GetProvider(attempt.ProviderKey) is not { Capabilities.IsCardNotPresent: true } provider)
                {
                    continue;
                }

                try
                {
                    var result = await provider.CancelAsync(new CancelPaymentContext { Session = sessions[0], Attempt = attempt, Reason = Reason, VoidOnly = true, OnlyIfUnpaid = true }, cancellationToken);

                    if (!result.Succeeded)
                    {
                        _logger.LogWarning("Payment attempt '{AttemptId}' of a blocked payer could not be canceled: {Error}", attempt.ItemId, result.ErrorMessage);

                        continue;
                    }
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    _logger.LogWarning(exception, "Payment attempt '{AttemptId}' of a blocked payer could not be canceled at the provider.", attempt.ItemId);

                    continue;
                }

                attempt.State = PaymentAttemptState.Failed;
                attempt.FailureReason = Reason;

                await _attemptStore.UpdateAsync(attempt, cancellationToken);
                canceled = true;

                _logger.LogWarning("Payment attempt '{AttemptId}' of checkout '{SessionId}' was canceled because the payer that began it was blocked.", attempt.ItemId, attempt.SessionId);
            }

            // Committed before the lock is released, so the engine never completes a payment this has just failed.
            if (canceled)
            {
                await _session.SaveChangesAsync(cancellationToken);
            }
        }
    }
}
