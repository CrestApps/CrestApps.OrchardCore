using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.Checkout;

namespace CrestApps.OrchardCore.AgenticCommerce.Core.Services;

/// <summary>
/// Who the store checkout of an agent checkout belongs to.
/// </summary>
public sealed partial class AgentCheckoutService
{
    // The store checkout takes whoever makes the request as its owner: the agent platform, or, for the store's assistant,
    // the guest token goes to an MCP client or a text provider that only speaks for the shopper. It belongs to the linked
    // buyer, or to nobody until the hand-off link gives it to the buyer's browser. Only a request of the buyer's own
    // browser keeps the token it was given.
    private async Task SetOwnerAsync(CheckoutSession session, AgentCheckout checkout, AgentCheckoutContext context, CancellationToken cancellationToken)
    {
        var keepsToken = session.GuestTokenHash is null || context?.IsBuyersBrowser == true;

        if (keepsToken && string.Equals(session.OwnerId, checkout.UserId, StringComparison.Ordinal))
        {
            return;
        }

        session.OwnerId = checkout.UserId;
        session.GuestTokenHash = null;

        await _sessions.SaveAsync(session, cancellationToken);
    }
}
