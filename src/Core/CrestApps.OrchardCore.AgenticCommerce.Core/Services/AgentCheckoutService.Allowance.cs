using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.AgenticCommerce.Models;
using CrestApps.OrchardCore.Orders.Core.Models;
using Microsoft.Extensions.Logging;
using YesSql;

namespace CrestApps.OrchardCore.AgenticCommerce.Core.Services;

/// <summary>
/// Making a new checkout within the platform's allowance of open checkouts.
/// </summary>
public sealed partial class AgentCheckoutService
{
    // The checkout, priced and started already, is counted and made under the platform's lock and committed before the
    // lock is let go, so parallel requests can't open more than the platform may; the lock is held for nothing else. A
    // caller in the middle of a unit of work of its own (the store assistant's tool) gets the checkout in that unit of
    // work instead, uncommitted: a commit would detach what it loaded. A checkout refused here lets go of what was
    // started for it, such as the store checkout holding its stock.
    internal async Task<AgentCheckoutResult> OpenWithinAllowanceAsync(AgentCheckout checkout, AgentCheckoutView view, AgentCheckoutContext context, AgenticCommerceSettings settings, CancellationToken cancellationToken)
    {
        if (!context.OwnsUnitOfWork)
        {
            await _store.CreateAsync(checkout, cancellationToken);

            return new AgentCheckoutResult { Checkout = checkout, View = view };
        }

        var allowance = await _store.EnterAllowanceAsync(_locks, context, settings, cancellationToken);

        await using (allowance)
        {
            if (!allowance.IsBusy && !allowance.IsFull)
            {
                await _store.CreateAsync(checkout, cancellationToken);
                await _session.SaveChangesAsync(cancellationToken);

                return new AgentCheckoutResult { Checkout = checkout, View = view };
            }
        }

        await LetGoOfRefusedAsync(checkout, cancellationToken);

        return allowance.IsBusy
            ? AgentCheckoutResult.Fail(AgentCheckoutFailure.Busy, S["Another checkout is being opened for this platform. Try again in a moment."])
            : AgentCheckoutResult.Fail(AgentCheckoutFailure.TooMany, S["Too many checkouts are open. Complete or cancel some first."]);
    }

    // A new checkout that is refused lets go of what was started for it. The engine doesn't cancel a checkout whose lock it
    // can't take, because somebody may be paying it. Nobody can be paying this one, or ever will: its id never left this
    // request. So its order is canceled here then, which lets go of the stock. The store checkout itself expires like any
    // other.
    private async Task LetGoOfRefusedAsync(AgentCheckout checkout, CancellationToken cancellationToken)
    {
        var orderId = checkout.OrderId;

        await ReleaseAsync(checkout, await GetSessionAsync(checkout, cancellationToken), cancellationToken);

        // An order the engine canceled with its checkout is left as it is.
        if (string.IsNullOrEmpty(orderId) ||
            await _orderStore.FindByIdAsync(orderId, cancellationToken) is not { } order ||
            !await _orders.CancelAsync(order, OrderCancelReason.CheckoutCanceled, cancellationToken))
        {
            return;
        }

        try
        {
            await _session.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyException exception)
        {
            await _session.CancelAsync();

            _logger.LogWarning(exception, "What order '{OrderNumber}' of a refused agent checkout held couldn't be let go right away; it is when its hold expires.", order.OrderNumber);
        }
    }

    // The new order's stock hold is committed at once, so a buyer who just took the last units elsewhere makes this one
    // fail cleanly instead of selling them twice. A caller in the middle of a unit of work of its own (the store
    // assistant's tool, inside a chat turn) is never committed under it: a commit would detach the documents it loaded,
    // and its later save would add second copies of them. Its hold is committed, and checked, with its own unit of work,
    // where a conflict fails that whole save instead.
    private async Task<bool> CommitStockHoldAsync(AgentCheckoutContext context, List<AgentCheckoutMessage> messages, CancellationToken cancellationToken)
    {
        if (context is { OwnsUnitOfWork: false })
        {
            return true;
        }

        try
        {
            await _session.SaveChangesAsync(cancellationToken);

            return true;
        }
        catch (ConcurrencyException)
        {
            await _session.CancelAsync();
            messages.Add(AgentCheckoutMessage.Error(AgentMessageCodes.OutOfStock, null, S["Someone else is buying the same items right now. Try again."]));

            return false;
        }
    }
}
