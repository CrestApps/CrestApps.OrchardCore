using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.AgenticCommerce.Models;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;

namespace CrestApps.OrchardCore.AgenticCommerce.Core.Services;

/// <content>
/// Lets go of a store checkout that can't be paid any more, such as for its currency.
/// </content>
public sealed partial class AgentCheckoutService
{
    // Names the store checkout that was let go of, until an answer to a completion or an update showed the total of the new one.
    private const string ReplacedProperty = "store.replaced";

    // Pays the checkout. The store takes no payment for an order stored without a currency that isn't certain, or in a store
    // checkout that bills another one, such as one that was open while the store was updated. The items are priced again then, in
    // a new store checkout, and the agent is asked to look at the new total before it pays that.
    internal async Task PayInItsCurrencyAsync(AgentCheckout checkout, AgentCheckoutContext context, AgentCheckoutView view, AgentPayment payment, CancellationToken cancellationToken)
    {
        checkout.PaymentMessage = null;
        checkout.EscalationUrl = null;

        if (!await PayAsync(checkout, context, view, payment, cancellationToken))
        {
            return;
        }

        // Stored together with the closing, so the agent is asked whatever becomes of this answer. It means nothing when the store
        // checkout isn't closed.
        if (await _store.FindByIdAsync(checkout.ItemId, cancellationToken) is { } stored)
        {
            stored.SetProperty(ReplacedProperty, checkout.CheckoutSessionId);
            await _store.UpdateAsync(stored, cancellationToken);
        }

        // A payment that was only opened, such as one that waited for the buyer's bank, is closed at the provider first. When the
        // money may be taken after all, such as by a charge the provider never answered, nothing is let go of: that payment
        // completes the order, and a new checkout would charge the buyer again.
        var closed = await _engine.CloseUnpaidAsync(checkout.CheckoutSessionId, "The order is in another currency now.", cancellationToken);

        checkout.SetProperty(ReplacedProperty, closed is { Status: CheckoutCompletionStatus.Canceled } ? checkout.CheckoutSessionId : null);
    }

    // Brings the checkout up to date for a completion or an update, whose answer the agent looks at, and returns whether it can be
    // paid: not while the agent has yet to be asked to look at its new total.
    private async Task<(AgentCheckoutView View, bool CanPay)> SyncToPayAsync(AgentCheckout checkout, AgentCheckoutContext context, CancellationToken cancellationToken)
    {
        var isReplaced = await IsReplacedAsync(checkout, cancellationToken);

        if (isReplaced && !await IsBeingPaidAsync(checkout, cancellationToken))
        {
            checkout.PaymentMessage = GetTotalChangedMessage();
        }

        var view = await SyncReplacedAsync(checkout, context, cancellationToken);
        var isReady = view.Status == AgentCheckoutStatus.ReadyForComplete;

        if (isReplaced && isReady)
        {
            checkout.SetProperty(ReplacedProperty, null);
        }

        return (view, isReady && !isReplaced);
    }

    // Brings the checkout up to date. When this replaces the store checkout that was let go of, nothing of that one's payment is left
    // to do, and the agent is told that the total changed.
    private async Task<AgentCheckoutView> SyncReplacedAsync(AgentCheckout checkout, AgentCheckoutContext context, CancellationToken cancellationToken)
    {
        if (!checkout.IsTerminal &&
            (string.IsNullOrEmpty(checkout.CheckoutSessionId) || checkout.CheckoutSessionId == checkout.GetProperty(ReplacedProperty)) &&
            await IsReplacedAsync(checkout, cancellationToken))
        {
            checkout.Authentication = null;
            checkout.EscalationUrl = null;
            checkout.PaymentMessage = GetTotalChangedMessage();
        }

        return await SyncAsync(checkout, context, cancellationToken);
    }

    private async Task<bool> IsReplacedAsync(AgentCheckout checkout, CancellationToken cancellationToken)
        => checkout.GetProperty(ReplacedProperty) is { Length: > 0 } sessionId &&
            await _sessions.GetAsync(sessionId, cancellationToken) is { Status: CheckoutSessionStatus.Canceled };

    private AgentCheckoutMessage GetTotalChangedMessage()
        => AgentCheckoutMessage.Error(AgentMessageCodes.PriceChanged, null, S["The total changed. Review the checkout and complete it again."], AgentMessageSeverity.RequiresBuyerReview);
}
