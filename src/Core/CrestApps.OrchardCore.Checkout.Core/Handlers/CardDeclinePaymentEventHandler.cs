using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Throttling;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.Logging;
using OrchardCore.Entities;
using OrchardCore.Locking.Distributed;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Checkout.Core.Handlers;

/// <summary>
/// Counts the declines a provider reports by webhook. A provider that confirms the card in the browser, such as Stripe,
/// begins the payment with a client secret and the card is declined at the provider, so neither the begin nor the
/// reconciliation sweep sees it: the buyer can try card after card against one secret. Each failure counts for the
/// card-testing protection. After a few on one payment, or once the network or customer it was begun from is blocked, the
/// payment is canceled at the provider and the attempt failed, so the buyer must begin a new payment, which the gate can
/// refuse. Once the network, customer or agent platform is blocked, its other live payments are canceled too, so client
/// secrets opened before the block take no more cards. A subscription's first payment counts the same way, through the failed first
/// invoice. A decline against a payment set aside when the checkout changed, whose provider reference it names, counts
/// too, and cancels that payment while it is unpaid: its client secret should be dead, and one that isn't must not take
/// cards uncounted.
/// </summary>
public sealed class CardDeclinePaymentEventHandler : PaymentEventBase
{
    /// <summary>
    /// The metadata key a provider sends the checkout attempt's id back in.
    /// </summary>
    public const string AttemptIdDataKey = "checkout_attempt_id";

    /// <summary>
    /// The event data key a provider sets to <c>true</c> for a payment the server made without the payer present.
    /// </summary>
    public const string OffSessionDataKey = "off_session";

    private const string Reason = "Too many cards were declined for this payment.";

    private const string BlockedReason = "Too many cards were declined from the network, by the customer or through the agent platform that began this payment.";

    // The most other checkouts of a blocked network, customer or agent platform whose payments one decline cancels: each is a call to the
    // provider inside the webhook. A payment left over is canceled at its own first decline.
    private const int MaxOtherCheckoutsCanceled = 20;

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(2);

    private readonly IPaymentAttemptStore _attemptStore;
    private readonly ICheckoutSessionStore _sessionStore;
    private readonly IPaymentDeclineRecorder _declineRecorder;
    private readonly IAttemptLimiter _limiter;
    private readonly ICheckoutPaymentProviderResolver _providerResolver;
    private readonly IDistributedLock _distributedLock;
    private readonly ILiveCheckoutLookup _liveCheckouts;
    private readonly ISession _session;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="CardDeclinePaymentEventHandler"/> class.
    /// </summary>
    public CardDeclinePaymentEventHandler(
        IPaymentAttemptStore attemptStore,
        ICheckoutSessionStore sessionStore,
        IPaymentDeclineRecorder declineRecorder,
        IAttemptLimiter limiter,
        ICheckoutPaymentProviderResolver providerResolver,
        IDistributedLock distributedLock,
        ILiveCheckoutLookup liveCheckouts,
        ILogger<CardDeclinePaymentEventHandler> logger,
        ISession session = null)
    {
        _attemptStore = attemptStore;
        _sessionStore = sessionStore;
        _declineRecorder = declineRecorder;
        _limiter = limiter;
        _providerResolver = providerResolver;
        _distributedLock = distributedLock;
        _liveCheckouts = liveCheckouts;
        _session = session;
        _logger = logger;
    }

    /// <inheritdoc/>
    public override Task PaymentFailedAsync(PaymentFailedContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        return DeclinedAsync(context, context.TransactionId, cancellationToken);
    }

    /// <inheritdoc/>
    public override Task SubscriptionPaymentFailedAsync(SubscriptionPaymentFailedContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        // A subscription checkout's attempt holds the subscription, and its first invoice's declines come as a subscription
        // payment failure carrying the subscription's metadata. A renewal's attempt finished long ago and counts nothing.
        return DeclinedAsync(context, context.SubscriptionId, cancellationToken);
    }

    private async Task DeclinedAsync(PaymentEventContextBase context, string providerReference, CancellationToken cancellationToken)
    {
        if (!context.Data.TryGetValue(AttemptIdDataKey, out var value) || value?.ToString() is not { Length: > 0 } attemptId)
        {
            return;
        }

        var attempt = await _attemptStore.FindByIdAsync(attemptId, cancellationToken);

        // Only a live attempt of this provider's payment, or a set-aside one whose payment it names: a stale or replayed
        // event about a finished one counts nothing.
        if (!IsLive(attempt, providerReference) && !IsSetAsideButOpen(attempt, providerReference))
        {
            return;
        }

        var sessions = await _sessionStore.GetManyAsync([attempt.SessionId], cancellationToken);
        var session = sessions.Count > 0 ? sessions[0] : null;

        if (session is null)
        {
            return;
        }

        // The counters live in the cache, not in the transaction the webhook commits: an event the provider delivers again,
        // because a later handler failed, must not count the same decline twice. A redelivery may still cancel below.
        if (await IsFirstDeliveryAsync(context.EventId, cancellationToken))
        {
            // A charge the server made without the payer present (a staff charge, an autopay) has no card tester behind it.
            if (!IsOffSession(attempt, context))
            {
                await _declineRecorder.RecordAsync(session, attempt, cancellationToken);
            }

            await _limiter.RecordFailureAsync(CheckoutConstants.AttemptPolicies.PaymentDeclineAttempt, attempt.ItemId, cancellationToken);
        }

        var state = await ReadBlocksAsync(session, attempt, cancellationToken);

        if (!attempt.IsSuperseded && state.MayTakeAnotherCard)
        {
            return;
        }

        await CancelAsync(session, attempt, providerReference, Reason, cancellationToken);

        // The network, customer or platform is stopped at begin from now on, but the client secrets opened before still take
        // cards at the provider: each of those payments is canceled now, not at its own first decline.
        if (state.BlockedNetwork is not null || state.BlockedCustomer is not null || state.BlockedPlatform is not null)
        {
            await CancelOtherLivePaymentsAsync(session, attempt.ItemId, state, cancellationToken);
        }
    }

    // The attempt says so from its begin; the provider's metadata says so too, for an event that arrives before the begin
    // committed its attempt.
    private static bool IsOffSession(PaymentAttempt attempt, PaymentEventContextBase context)
        => attempt.IsOffSession ||
            (context.Data.TryGetValue(OffSessionDataKey, out var value) && string.Equals(value?.ToString(), "true", StringComparison.OrdinalIgnoreCase));

    private static bool IsLive(PaymentAttempt attempt, string providerReference)
        => attempt is not null &&
            !attempt.IsSuperseded &&
            attempt.State is PaymentAttemptState.Created or PaymentAttemptState.Pending &&
            (string.IsNullOrEmpty(attempt.ProviderReference) || string.IsNullOrEmpty(providerReference) || string.Equals(attempt.ProviderReference, providerReference, StringComparison.Ordinal));

    // A payment set aside when the checkout changed, whose decline names its own provider reference: its client secret
    // is still taking cards at the provider.
    private static bool IsSetAsideButOpen(PaymentAttempt attempt, string providerReference)
        => attempt is { IsSuperseded: true } &&
            !string.IsNullOrEmpty(attempt.ProviderReference) &&
            string.Equals(attempt.ProviderReference, providerReference, StringComparison.Ordinal);

    private async Task<bool> IsFirstDeliveryAsync(string eventId, CancellationToken cancellationToken)
        => string.IsNullOrEmpty(eventId) ||
            (await _limiter.AcquireAsync(CheckoutConstants.AttemptPolicies.PaymentDeclineEvent, eventId, cancellationToken)).Allowed;

    // Whether the payment may stay open for another card, and which network or customer is blocked. The counters are read,
    // not counted: a counter whose lock could not be taken answers "refused" when counting, and that is no reason to cancel
    // a buyer's payment after one decline. Each block is checked here as well as at begin, so a network or customer that is
    // blocked can't keep trying cards against the client secrets of payments it began before. A proxy every buyer shares is
    // never blocked as a network.
    private async Task<BlockState> ReadBlocksAsync(CheckoutSession session, PaymentAttempt attempt, CancellationToken cancellationToken)
    {
        var state = new BlockState
        {
            AttemptSpent = !(await _limiter.PeekAsync(CheckoutConstants.AttemptPolicies.PaymentDeclineAttempt, attempt.ItemId, cancellationToken)).Allowed,
        };

        if (session.TryGet<CheckoutClientInfo>(out var client) && !string.IsNullOrEmpty(client.NetworkKey) && !client.NetworkIsProxy)
        {
            if (!(await _limiter.PeekAsync(CheckoutConstants.AttemptPolicies.PaymentDeclineNetwork, client.NetworkKey, cancellationToken)).Allowed)
            {
                state.BlockedNetwork = client.NetworkKey;
            }

            if (ClientNetworkKey.SiteOf(client.NetworkKey) is { } site &&
                !string.Equals(site, client.NetworkKey, StringComparison.Ordinal) &&
                !(await _limiter.PeekAsync(CheckoutConstants.AttemptPolicies.PaymentDeclineSite, site, cancellationToken)).Allowed)
            {
                state.OtherBlock = true;
            }

            if (ClientNetworkKey.GetAgentPlatform(client.NetworkKey) is { } platform &&
                !(await _limiter.PeekAsync(CheckoutConstants.AttemptPolicies.PaymentDeclineAgentPlatform, platform, cancellationToken)).Allowed)
            {
                state.BlockedPlatform = platform;
            }
        }

        if (!string.IsNullOrEmpty(session.OwnerId) &&
            !(await _limiter.PeekAsync(CheckoutConstants.AttemptPolicies.PaymentDeclineCustomer, session.OwnerId, cancellationToken)).Allowed)
        {
            state.BlockedCustomer = session.OwnerId;
        }

        return state;
    }

    // Cancels the other live payments of a blocked network, customer or agent platform: those of its other live checkouts,
    // found by the network's or the platform's hash or the owner, and any other of this checkout. A charge the server made
    // without the payer, and a payment of a provider that takes no card online, are left alone.
    private async Task CancelOtherLivePaymentsAsync(CheckoutSession session, string declinedAttemptId, BlockState state, CancellationToken cancellationToken)
    {
        var ids = new List<string> { session.SessionId };

        ids.AddRange(await _liveCheckouts.ListLiveSessionIdsAsync(state.BlockedNetwork, state.BlockedCustomer, state.BlockedPlatform, MaxOtherCheckoutsCanceled, cancellationToken));

        var others = await _sessionStore.GetManyAsync(ids.Distinct(StringComparer.Ordinal).Take(MaxOtherCheckoutsCanceled + 1), cancellationToken);

        foreach (var other in others)
        {
            foreach (var attempt in await _attemptStore.GetBySessionAsync(other.SessionId, cancellationToken))
            {
                if (string.Equals(attempt.ItemId, declinedAttemptId, StringComparison.Ordinal) ||
                    attempt.IsOffSession ||
                    !IsLive(attempt, attempt.ProviderReference) ||
                    _providerResolver.GetProvider(attempt.ProviderKey)?.Capabilities?.IsCardNotPresent != true)
                {
                    continue;
                }

                await CancelAsync(other, attempt, attempt.ProviderReference, BlockedReason, cancellationToken);
            }
        }
    }

    // Under the checkout's lock, the one the engine takes to complete a payment, so a payment being completed is not failed
    // at the same time. The provider cancels only a payment that took nothing: one the buyer paid with a later card, whose
    // success was not processed yet, is left paid and never refunded from here. A set-aside payment is canceled and left
    // as the edit that set it aside left it.
    private async Task CancelAsync(CheckoutSession session, PaymentAttempt read, string providerReference, string reason, CancellationToken cancellationToken)
    {
        var attemptId = read.ItemId;
        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(CheckoutConstants.SessionLockPrefix + session.SessionId, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            _logger.LogWarning("Payment attempt '{AttemptId}' had too many declined cards but its checkout was busy; the next decline cancels it.", attemptId);

            return;
        }

        await using (locker)
        {
            // Read again from the database: the session hands back the copy it read before the lock, and an edit that set the
            // attempt aside since would be overwritten with "failed".
            _session?.Detach(read);

            var attempt = await _attemptStore.FindByIdAsync(attemptId, cancellationToken);
            var setAside = IsSetAsideButOpen(attempt, providerReference);

            if (!(setAside || IsLive(attempt, providerReference)) || _providerResolver.GetProvider(attempt.ProviderKey) is not { } provider)
            {
                return;
            }

            try
            {
                var canceled = await provider.CancelAsync(new CancelPaymentContext { Session = session, Attempt = attempt, Reason = reason, OnlyIfUnpaid = true }, cancellationToken);

                if (!canceled.Succeeded)
                {
                    _logger.LogWarning("Payment attempt '{AttemptId}' had too many declined cards but the provider would not cancel it: {Error}", attempt.ItemId, canceled.ErrorMessage);

                    return;
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogWarning(exception, "Payment attempt '{AttemptId}' had too many declined cards and could not be canceled at the provider.", attempt.ItemId);

                return;
            }

            if (setAside)
            {
                _logger.LogWarning("Payment attempt '{AttemptId}' of checkout '{SessionId}' was set aside but its payment took a card; it was canceled.", attempt.ItemId, attempt.SessionId);

                return;
            }

            attempt.State = PaymentAttemptState.Failed;
            attempt.FailureReason = reason;

            await _attemptStore.UpdateAsync(attempt, cancellationToken);

            _logger.LogWarning("Payment attempt '{AttemptId}' of checkout '{SessionId}' was canceled after too many declined cards.", attempt.ItemId, attempt.SessionId);
        }
    }

    private sealed class BlockState
    {
        // The payment's own limit of failed confirmations is used up.
        public bool AttemptSpent { get; init; }

        // The network that began the payment, when it is blocked.
        public string BlockedNetwork { get; set; }

        // The customer the checkout belongs to, when they are blocked.
        public string BlockedCustomer { get; set; }

        // The agent platform whose buyer began the payment, when it is blocked.
        public string BlockedPlatform { get; set; }

        // The IPv6 site is blocked.
        public bool OtherBlock { get; set; }

        public bool MayTakeAnotherCard
            => !AttemptSpent && BlockedNetwork is null && BlockedCustomer is null && BlockedPlatform is null && !OtherBlock;
    }
}
