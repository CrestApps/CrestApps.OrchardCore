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

    // The store checkout takes whoever makes the request as its owner: the agent platform, or, for the store's assistant,
    // the guest token goes to an MCP client or a text provider that only speaks for the shopper. It belongs to the user
    // the agent checkout is for (the linked buyer, or the shopper who pressed Continue signed in), or to nobody until the
    // hand-off link gives it to the buyer's browser. Only a request of the buyer's own browser keeps what it was given, and
    // the address and browser the store noted are the buyer's only then. What that browser starts in place of a checkout
    // that ended stays with the user the ended one belonged to.
    private async Task SetOwnerAsync(CheckoutSession session, CheckoutSession previous, AgentCheckout checkout, AgentCheckoutContext context, CancellationToken cancellationToken)
    {
        var isBuyersBrowser = context?.IsBuyersBrowser == true;
        var ownerId = checkout.UserId ?? (isBuyersBrowser ? previous?.OwnerId : null);

        if (isBuyersBrowser && string.Equals(session.OwnerId, ownerId, StringComparison.Ordinal))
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
