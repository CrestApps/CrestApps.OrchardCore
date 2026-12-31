using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.Checkout;

namespace CrestApps.OrchardCore.AgenticCommerce.Core.Services;

/// <summary>
/// Who the store checkout of an agent checkout belongs to.
/// </summary>
public sealed partial class AgentCheckoutService
{
    /// <summary>
    /// Returns the key of the lock an agent checkout is changed under, by the agent's calls and when the hand-off link gives
    /// it to a buyer.
    /// </summary>
    /// <param name="checkoutId">The agent checkout's id.</param>
    public static string GetLockKey(string checkoutId)
        => "agent-checkout:" + checkoutId;

    // Who the store checkout and its order belong to: the linked buyer, or, when the buyer's own browser starts a checkout
    // in place of one that ended, whoever the ended one belonged to.
    private static string GetOwnerId(AgentCheckout checkout, CheckoutSession previous, AgentCheckoutContext context)
        => checkout.UserId ?? (context?.IsBuyersBrowser == true ? previous?.OwnerId : null);

    // The store checkout takes whoever makes the request as its owner: the agent platform, or, for the store's assistant,
    // the guest token goes to an MCP client or a text provider that only speaks for the shopper. It belongs to the linked
    // buyer, or to nobody until the hand-off link gives it to the buyer's browser. Only a request of the buyer's own
    // browser keeps what it was given, and the address and browser the store noted are the buyer's only then.
    private async Task SetOwnerAsync(CheckoutSession session, CheckoutSession previous, AgentCheckout checkout, AgentCheckoutContext context, CancellationToken cancellationToken)
    {
        var ownerId = GetOwnerId(checkout, previous, context);

        if (context?.IsBuyersBrowser == true && string.Equals(session.OwnerId, ownerId, StringComparison.Ordinal))
        {
            return;
        }

        session.OwnerId = ownerId;
        session.GuestTokenHash = null;
        session.IPAddress = null;
        session.AgentInfo = null;

        await _sessions.SaveAsync(session, cancellationToken);
    }
}
