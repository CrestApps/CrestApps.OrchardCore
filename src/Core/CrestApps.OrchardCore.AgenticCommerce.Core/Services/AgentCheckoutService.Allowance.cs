using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.AgenticCommerce.Models;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell.Scope;
using YesSql;

namespace CrestApps.OrchardCore.AgenticCommerce.Core.Services;

/// <summary>
/// Making a new checkout within the platform's allowance of open checkouts.
/// </summary>
public sealed partial class AgentCheckoutService
{
    // A new checkout is either made and counted, or let go of. Its order holds stock from the moment it is made, so from then
    // on neither an agent that stops waiting nor an error leaves it half made. One that joins its caller's unit of work is
    // stored, or not, with that.
    private async Task<AgentCheckoutResult> OpenAsync(AgentCheckout checkout, AgentCheckoutContext context, AgenticCommerceSettings settings, CancellationToken cancellationToken)
    {
        if (!context.OwnsUnitOfWork)
        {
            return await OpenWithinAllowanceAsync(checkout, await SyncAsync(checkout, context, cancellationToken), context, settings, cancellationToken);
        }

        try
        {
            return await OpenWithinAllowanceAsync(checkout, await SyncAsync(checkout, context, cancellationToken), context, settings, CancellationToken.None);
        }
        catch
        {
            // What isn't stored yet is dropped, which can be all of it. The order is stored before the rest.
            await _session.CancelAsync();
            await CancelOrderAsync(checkout.OrderId, checkout.CheckoutSessionId);

            throw;
        }
    }

    // The checkout, priced and started already, is counted and made under the platform's lock and committed before the
    // lock is let go, so parallel requests can't open more than the platform may; the lock is held for nothing else. A
    // caller in the middle of a unit of work of its own (the store assistant's tool) gets the checkout in that unit of
    // work instead, uncommitted: a commit would detach what it loaded. A checkout refused here lets go of what was
    // started for it, such as the store checkout holding its stock.
    internal async Task<AgentCheckoutResult> OpenWithinAllowanceAsync(AgentCheckout checkout, AgentCheckoutView view, AgentCheckoutContext context, AgenticCommerceSettings settings, CancellationToken cancellationToken)
    {
        checkout.SetProperty(AgentCheckout.ShopperProperty, AgentCheckoutAllowance.GetShopperKey(context));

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

        await LetGoOfRefusedAsync(checkout);

        return allowance.IsBusy
            ? AgentCheckoutResult.Fail(AgentCheckoutFailure.Busy, S["Another checkout is being opened for this platform. Try again in a moment."])
            : AgentCheckoutResult.Fail(AgentCheckoutFailure.TooMany, S["Too many checkouts are open. Complete or cancel some first."]);
    }

    // A new checkout that is refused lets go of what was started for it. The engine doesn't cancel a checkout whose lock it
    // can't take, because somebody may be paying it, and what it did is rolled back when the same stock changes at that
    // moment. Nobody should be paying this one: its id never left this request. So its order is canceled here when it is
    // still open and no payment was begun, which lets go of the stock. A store checkout that is left expires like any other.
    // All of it is finished even when the agent stopped waiting: the stock was held for it before, and nothing else lets go
    // of it soon.
    private async Task LetGoOfRefusedAsync(AgentCheckout checkout)
    {
        var orderId = checkout.OrderId;
        var storeCheckoutId = checkout.CheckoutSessionId;

        try
        {
            await ReleaseAsync(checkout, await GetSessionAsync(checkout, CancellationToken.None), messages: [], CancellationToken.None);

            // Saved before the order is canceled below, so that saving it later doesn't undo that.
            await _session.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception exception)
        {
            // What is left to save is dropped for the same reason. The checkout is refused, so nobody misses it.
            await _session.CancelAsync();

            _logger.LogError(exception, "The store checkout of a refused agent checkout couldn't be canceled, so only its order '{OrderId}' is.", orderId);
        }

        await CancelOrderAsync(orderId, storeCheckoutId);
    }

    // Cancels the stored order of a new checkout that isn't made after all, unless a payment of it was begun.
    private async Task CancelOrderAsync(string orderId, string storeCheckoutId)
    {
        if (string.IsNullOrEmpty(orderId))
        {
            return;
        }

        try
        {
            // In a scope of its own, because this one saves nothing any more when the engine's work was rolled back.
            await CheckoutScopes.RunAsync(ShellScope.Services, async services =>
                !await HasPaymentBegunAsync(services, storeCheckoutId) &&
                await services.GetRequiredService<IOrderStore>().FindByIdAsync(orderId, CancellationToken.None) is { } order &&
                await services.GetRequiredService<IOrderService>().CancelAsync(order, OrderCancelReason.CheckoutCanceled, CancellationToken.None));
        }
        catch (Exception exception)
        {
            // The agent is answered all the same.
            _logger.LogError(exception, "Order '{OrderId}' of an agent checkout that wasn't made couldn't be canceled. What it holds is let go when the hold expires.", orderId);
        }
    }

    // What the agent observed about the buyer was for the risk check, and who the checkout counts for is needed only while it
    // is open. Neither is kept after it ends.
    private static void ForgetTheRequest(AgentCheckout checkout)
    {
        checkout.Signals = [];
        checkout.SetProperty(AgentCheckout.ShopperProperty, null);
    }

    // The lock of the checkout isn't waited for: when none can be taken, that is why the checkout was refused.
    private static async Task<bool> HasPaymentBegunAsync(IServiceProvider services, string storeCheckoutId)
        => !string.IsNullOrEmpty(storeCheckoutId) &&
            (await services.GetRequiredService<IPaymentAttemptStore>().GetBySessionAsync(storeCheckoutId, CancellationToken.None))
                .Any(payment => payment.IsOpen() || payment.State == PaymentAttemptState.Succeeded);

    // The new order's stock hold is committed at once, so a buyer who just took the last units elsewhere makes this one
    // fail cleanly instead of selling them twice. A caller in the middle of a unit of work of its own (the store
    // assistant's tool, inside a chat turn) is never committed under it: a commit would detach the documents it loaded,
    // and its later save would add second copies of them. Its hold is committed, and checked, with its own unit of work,
    // where a conflict fails that whole save instead.
    private async Task<bool> CommitStockHoldAsync(AgentCheckout checkout, string orderId, AgentCheckoutContext context, List<AgentCheckoutMessage> messages, CancellationToken cancellationToken)
    {
        // Named before it is stored: a new checkout that isn't made after all lets go of the order it names.
        checkout.OrderId = orderId;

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
            checkout.OrderId = null;
            messages.Add(AgentCheckoutMessage.Error(AgentMessageCodes.OutOfStock, null, S["Someone else is buying the same items right now. Try again."]));

            return false;
        }
    }
}
