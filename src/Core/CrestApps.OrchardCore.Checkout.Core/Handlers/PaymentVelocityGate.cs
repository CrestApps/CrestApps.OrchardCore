using CrestApps.OrchardCore.Checkout.Core.Indexes;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Throttling;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Entities;
using OrchardCore.Settings;
using YesSql;

namespace CrestApps.OrchardCore.Checkout.Core.Handlers;

/// <summary>
/// The card-testing protection's gate. Before a provider that takes a card online is asked to charge it, it stops a
/// network or a signed-in customer whose declines reached the limit, a checkout that has begun too many payments, and,
/// during a store-wide run of declines, guests as the store chose. Always on: it needs no rate limit feature.
/// </summary>
/// <remarks>
/// The store's choice during a run of declines applies to signed-in customers who have never completed a checkout here
/// as well as to guests: an account costs a card tester nothing, so signing in proves nothing on its own, while a
/// completed purchase does. Customers who have bought before pay as usual.
/// </remarks>
public sealed class PaymentVelocityGate : ICheckoutPaymentGate
{
    private const int MaxCheckoutsRead = 20;

    // One budget for the store, whichever of its proxies a payment came through.
    private const string ProxiedStoreKey = "store";

    private readonly IAttemptLimiter _limiter;
    private readonly ICheckoutPaymentProviderResolver _providerResolver;
    private readonly IPaymentAttemptStore _attemptStore;
    private readonly ISiteService _siteService;
    private readonly ISession _session;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PaymentVelocityGate"/> class.
    /// </summary>
    public PaymentVelocityGate(
        IAttemptLimiter limiter,
        ICheckoutPaymentProviderResolver providerResolver,
        IPaymentAttemptStore attemptStore,
        ISiteService siteService,
        ISession session,
        IStringLocalizer<PaymentVelocityGate> stringLocalizer)
    {
        _limiter = limiter;
        _providerResolver = providerResolver;
        _attemptStore = attemptStore;
        _siteService = siteService;
        _session = session;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task BeginningAsync(CheckoutPaymentBeginningContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        // A charge the merchant starts on a saved card, such as a renewal or an autopay, has no card tester at the
        // keyboard. Stopping it during a run of declines would only make honest renewals fail.
        if (context.IsOffSession || string.IsNullOrEmpty(context.ProviderKey) || _providerResolver.GetProvider(context.ProviderKey)?.Capabilities?.IsCardNotPresent != true)
        {
            return;
        }

        var session = context.Flow.Session;
        var networkKey = session.TryGet<CheckoutClientInfo>(out var client) ? client.NetworkKey : null;
        var ownerId = session.OwnerId;

        // A proxy every buyer shares is never blocked as a network (the owner's choice for a store whose proxy's forwarded
        // address no one applies): five bad cards would otherwise stop card payments for the whole store.
        var countsPerNetwork = !string.IsNullOrEmpty(networkKey) && client?.NetworkIsProxy != true;

        if (countsPerNetwork &&
            !(await _limiter.PeekAsync(CheckoutConstants.AttemptPolicies.PaymentDeclineNetwork, networkKey, cancellationToken)).Allowed)
        {
            context.Refuse(S["We can't take another payment attempt right now. Please try again later or use another way to pay."]);

            return;
        }

        // An IPv6 caller rotating /64 networks inside one /48 is stopped by the declines of the whole site.
        if (countsPerNetwork &&
            ClientNetworkKey.SiteOf(networkKey) is { } site &&
            !string.Equals(site, networkKey, StringComparison.Ordinal) &&
            !(await _limiter.PeekAsync(CheckoutConstants.AttemptPolicies.PaymentDeclineSite, site, cancellationToken)).Allowed)
        {
            context.Refuse(S["We can't take another payment attempt right now. Please try again later or use another way to pay."]);

            return;
        }

        // A buyer an agent platform brings counts on its own, and the platform as a whole against a much higher limit.
        if (ClientNetworkKey.GetAgentPlatform(networkKey) is { } platform &&
            !(await _limiter.PeekAsync(CheckoutConstants.AttemptPolicies.PaymentDeclineAgentPlatform, platform, cancellationToken)).Allowed)
        {
            context.Refuse(S["We can't take another payment attempt right now. Please try again later or use another way to pay."]);

            return;
        }

        if (!string.IsNullOrEmpty(ownerId) &&
            !(await _limiter.PeekAsync(CheckoutConstants.AttemptPolicies.PaymentDeclineCustomer, ownerId, cancellationToken)).Allowed)
        {
            context.Refuse(S["We can't take another payment attempt right now. Please try again later or use another way to pay."]);

            return;
        }

        // Everything that can refuse without counting comes first: a press refused while the store pauses card payments, or
        // while its proxied budget is used up, must not use up the buyer's own checkout, which would stay refused long after.
        if (await GetStorePauseAsync(ownerId, cancellationToken) is { } pause)
        {
            context.Refuse(pause);

            return;
        }

        var countsForTheStore = client?.NetworkIsProxy == true && await CountsBehindAProxyAsync(session.SessionId, ownerId, cancellationToken);

        if (countsForTheStore && !(await _limiter.PeekAsync(CheckoutConstants.AttemptPolicies.PaymentBeginProxy, ProxiedStoreKey, cancellationToken)).Allowed)
        {
            context.Refuse(GetPausedMessage(ownerId));

            return;
        }

        if (!(await _limiter.AcquireAsync(CheckoutConstants.AttemptPolicies.PaymentBeginCheckout, session.SessionId, cancellationToken)).Allowed)
        {
            context.Refuse(S["We can't take another payment attempt right now. Please try again later or use another way to pay."]);

            return;
        }

        if (countsForTheStore && !(await _limiter.AcquireAsync(CheckoutConstants.AttemptPolicies.PaymentBeginProxy, ProxiedStoreKey, cancellationToken)).Allowed)
        {
            context.Refuse(GetPausedMessage(ownerId));
        }
    }

    private LocalizedString GetPausedMessage(string ownerId)
        => string.IsNullOrEmpty(ownerId)
            ? S["Card payments are paused for a little while. Please use another way to pay, or try again later."]
            : S["Card payments are paused for new accounts for a little while. Please use another way to pay, or try again later."];

    // A store-wide run of declines is testers rotating networks, so no single network is stopped. The store's choice applies
    // to guests and to accounts that never completed a checkout, which a tester can open for free. Returns what to tell the
    // buyer, or null when they may pay.
    private async Task<LocalizedString> GetStorePauseAsync(string ownerId, CancellationToken cancellationToken)
    {
        if ((await _limiter.PeekAsync(CheckoutConstants.AttemptPolicies.PaymentDeclineStore, PaymentDeclineRecorder.StoreKey, cancellationToken)).Allowed)
        {
            return null;
        }

        var settings = (await _siteService.GetSiteSettingsAsync()).GetOrCreate<PaymentProtectionSettings>();

        if (settings.OnDeclineSpike == DeclineSpikeAction.Notify)
        {
            return null;
        }

        if (!string.IsNullOrEmpty(ownerId))
        {
            return await HasCompletedCheckoutAsync(ownerId, cancellationToken) ? null : GetPausedMessage(ownerId);
        }

        return settings.OnDeclineSpike switch
        {
            DeclineSpikeAction.RequireSignIn => S["Please sign in to pay by card, or use another way to pay."],
            DeclineSpikeAction.PauseGuestCards => GetPausedMessage(ownerId),
            _ => null,
        };
    }

    // Behind a proxy whose forwarded address no one applied, visitors can't be told apart by network, and a card tester starts
    // a checkout for each card. So the checkouts there that begin a card payment share a much higher budget. Everybody shares
    // it, so it takes as little as it can: a checkout counts once however often its buyer presses Pay, a payment that takes
    // no card online never gets here, and a customer who has bought before is neither counted nor stopped.
    private async Task<bool> CountsBehindAProxyAsync(string checkoutId, string ownerId, CancellationToken cancellationToken)
    {
        var attempts = await _attemptStore.GetBySessionAsync(checkoutId, cancellationToken);

        return !attempts.Any(attempt => _providerResolver.GetProvider(attempt.ProviderKey)?.Capabilities?.IsCardNotPresent == true) &&
            (string.IsNullOrEmpty(ownerId) || !await HasCompletedCheckoutAsync(ownerId, cancellationToken));
    }

    // A completed checkout proves a buyer only when money moved: a payment the provider captured, for more than nothing,
    // from a provider that doesn't defer payment. Bank Transfer, Cash on Delivery, Pay Later and a free order complete a
    // checkout for free, so a card tester could otherwise buy their way past the pause. The most recent checkouts are read.
    private async Task<bool> HasCompletedCheckoutAsync(string ownerId, CancellationToken cancellationToken)
    {
        var completed = await _session.QueryIndex<CheckoutSessionIndex>(index => index.OwnerId == ownerId && index.Status == CheckoutSessionStatus.Completed)
            .OrderByDescending(index => index.CompletedUtc)
            .Take(MaxCheckoutsRead)
            .ListAsync(cancellationToken);

        foreach (var checkout in completed)
        {
            var attempts = await _attemptStore.GetBySessionAsync(checkout.SessionId, cancellationToken);

            if (attempts.Any(attempt => attempt.State == PaymentAttemptState.Succeeded &&
                attempt.ConfirmedAmount > 0 &&
                _providerResolver.GetProvider(attempt.ProviderKey)?.Capabilities is { DefersPayment: false }))
            {
                return true;
            }
        }

        return false;
    }
}
