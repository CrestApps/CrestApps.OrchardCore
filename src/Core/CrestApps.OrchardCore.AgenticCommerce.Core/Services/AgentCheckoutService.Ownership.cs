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
    // the agent checkout is for (the linked buyer, or the shopper who pressed Continue signed in), to the buyer who had the
    // store checkout it replaces, or to nobody until the hand-off link gives it to the buyer's browser. Only a request of the
    // buyer's own browser keeps what it was given, and the address and browser the store noted are the buyer's only then.
    private async Task SetOwnerAsync(CheckoutSession session, CheckoutSession before, AgentCheckout checkout, AgentCheckoutContext context, CancellationToken cancellationToken)
    {
        if (before is null && context?.IsBuyersBrowser == true && string.Equals(session.OwnerId, checkout.UserId, StringComparison.Ordinal))
        {
            return;
        }

        // A guest's browser has the token of the one before: with it, the link opens this one there, and in no other browser.
        session.OwnerId = checkout.UserId ?? before?.OwnerId;
        session.GuestTokenHash = string.IsNullOrEmpty(session.OwnerId) ? before?.GuestTokenHash : null;
        session.IPAddress = null;
        session.AgentInfo = null;

        await _sessions.SaveAsync(session, cancellationToken);
    }

    // Lets go of a store checkout that is replaced or can't go on, and notes whose it was.
    private async Task ReleaseAsync(AgentCheckout checkout, CheckoutSession session, CancellationToken cancellationToken)
    {
        await NoteBuyerAsync(checkout, session, cancellationToken);

        if (session?.Status == CheckoutSessionStatus.Pending)
        {
            await _engine.CancelAsync(session.SessionId, "The agent changed the items.", cancellationToken);
        }

        checkout.CheckoutSessionId = null;
        checkout.OrderId = null;
        checkout.AppliedLines = null;
        checkout.AppliedContact = null;
        checkout.AppliedFulfillment = null;
    }

    private async Task NoteBuyerAsync(AgentCheckout checkout, CheckoutSession session, CancellationToken cancellationToken)
    {
        if (session is null || (string.IsNullOrEmpty(session.OwnerId) && string.IsNullOrEmpty(session.GuestTokenHash)))
        {
            return;
        }

        // One the guest didn't open yet has the token of the one before it, which stays the one their browser knows.
        if (string.IsNullOrEmpty(session.OwnerId) &&
            string.Equals(session.GuestTokenHash, (await FindBuyersSessionAsync(checkout, cancellationToken))?.GuestTokenHash, StringComparison.Ordinal))
        {
            return;
        }

        checkout.BuyersCheckoutSessionId = session.SessionId;
    }

    private async Task<CheckoutSession> FindBuyersSessionAsync(AgentCheckout checkout, CancellationToken cancellationToken)
        => string.IsNullOrEmpty(checkout.BuyersCheckoutSessionId) ? null : await _sessions.GetAsync(checkout.BuyersCheckoutSessionId, cancellationToken);

    // Reads the checkout under its lock, as it is now. What the request read before it had the lock may have changed since,
    // and a commit makes YesSql forget it. A caller in the middle of a unit of work of its own is never committed under it.
    private async Task<AgentCheckout> ReadLockedAsync(AgentCheckoutContext context, string id, CancellationToken cancellationToken)
    {
        if (context is not { OwnsUnitOfWork: false })
        {
            await _session.SaveChangesAsync(cancellationToken);
        }

        return await _store.FindByIdAsync(id, cancellationToken);
    }
}
