using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Core.Throttling;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Entities;

namespace CrestApps.OrchardCore.Checkout.Core.Handlers;

/// <summary>
/// Once, when the card-testing protection first blocks one payer, cancels that payer's other live card payments, so client
/// secrets opened before the block take no more cards. One payer is a signed-in customer, or an agent platform's buyer,
/// whose key names one buyer. A network (an address many buyers can share, behind carrier-grade NAT or a company gateway)
/// and an agent platform (every buyer it brings) are never one payer: blocking them only refuses new payments, so one
/// buyer's declines can't cancel other buyers' payments, those in 3-D Secure included. Each checkout is canceled after the
/// request was answered, in a scope of its own (<see cref="BlockedPaymentCanceler"/>).
/// </summary>
public sealed class BlockedPayerPaymentsBlockHandler : IPaymentDeclineBlockHandler
{
    // The most checkouts of one blocked payer whose payments are canceled. A payment left over is canceled at its own
    // first decline, which the blocked payer's own check refuses another card on.
    private const int MaxCheckoutsCanceled = 20;

    private readonly ICheckoutSessionStore _sessionStore;
    private readonly ILiveCheckoutLookup _liveCheckouts;
    private readonly IPaymentFollowUpScheduler _followUps;

    /// <summary>
    /// Initializes a new instance of the <see cref="BlockedPayerPaymentsBlockHandler"/> class.
    /// </summary>
    public BlockedPayerPaymentsBlockHandler(
        ICheckoutSessionStore sessionStore,
        ILiveCheckoutLookup liveCheckouts,
        IPaymentFollowUpScheduler followUps)
    {
        _sessionStore = sessionStore;
        _liveCheckouts = liveCheckouts;
        _followUps = followUps;
    }

    /// <inheritdoc/>
    public async Task BlockedAsync(PaymentDeclineBlock block, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(block);

        var isCustomer = string.Equals(block.Policy, CheckoutConstants.AttemptPolicies.PaymentDeclineCustomer, StringComparison.Ordinal);
        var isNetwork = string.Equals(block.Policy, CheckoutConstants.AttemptPolicies.PaymentDeclineNetwork, StringComparison.Ordinal);

        if ((!isCustomer && !isNetwork) || string.IsNullOrEmpty(block.CheckoutSessionId))
        {
            return;
        }

        var sessions = await _sessionStore.GetManyAsync([block.CheckoutSessionId], cancellationToken);

        if (sessions.Count == 0)
        {
            return;
        }

        var session = sessions[0];
        string buyerKey = null;
        string ownerId = null;

        if (isCustomer)
        {
            ownerId = session.OwnerId;
        }
        else if (session.TryGet<CheckoutClientInfo>(out var client) && ClientNetworkKey.GetAgentPlatform(client.NetworkKey) is not null)
        {
            // An agent buyer's key names one buyer; an address names a network, which is never one payer.
            buyerKey = client.NetworkKey;
        }

        if (string.IsNullOrEmpty(ownerId) && string.IsNullOrEmpty(buyerKey))
        {
            return;
        }

        var ids = await _liveCheckouts.ListLiveSessionIdsAsync(buyerKey, ownerId, MaxCheckoutsCanceled, cancellationToken);
        var work = ids
            .Select(sessionId => (Func<IServiceProvider, Task>)(services => services.GetRequiredService<BlockedPaymentCanceler>().CancelLivePaymentsAsync(sessionId, block.AttemptId)))
            .ToArray();

        if (work.Length > 0)
        {
            await _followUps.ScheduleAsync(work, cancellationToken);
        }
    }
}
