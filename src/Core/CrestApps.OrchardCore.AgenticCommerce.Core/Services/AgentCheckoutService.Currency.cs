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
    // Pays the checkout. The store takes no payment for an order stored without a currency that isn't certain, or in a store
    // checkout that bills another one, such as one that was open while the store was updated. The items are priced again then, in
    // a new store checkout, and the agent is asked to look at the new total before it pays that. The caller finishes what follows
    // also when the agent stopped waiting, so its retry finds that answer.
    internal async Task PayInItsCurrencyAsync(AgentCheckout checkout, AgentCheckoutContext context, AgentCheckoutView view, AgentPayment payment, CancellationToken cancellationToken)
    {
        checkout.PaymentMessage = null;
        checkout.EscalationUrl = null;

        // A payment that was only opened, such as one that waited for the buyer's bank, is closed at the provider first. When the
        // money may be taken after all, such as by a charge the provider never answered, nothing is let go of: that payment
        // completes the order, and a new checkout would charge the buyer again.
        if (!await PayAsync(checkout, context, view, payment, cancellationToken) ||
            await _engine.CloseUnpaidAsync(checkout.CheckoutSessionId, "The order is in another currency now.", cancellationToken) is not { Status: CheckoutCompletionStatus.Canceled })
        {
            return;
        }

        checkout.Authentication = null;
        checkout.EscalationUrl = null;
        checkout.AppliedLines = null;
        checkout.PaymentMessage = AgentCheckoutMessage.Error(AgentMessageCodes.PriceChanged, null, S["The total changed. Review the checkout and complete it again."], AgentMessageSeverity.RequiresBuyerReview);
    }
}
