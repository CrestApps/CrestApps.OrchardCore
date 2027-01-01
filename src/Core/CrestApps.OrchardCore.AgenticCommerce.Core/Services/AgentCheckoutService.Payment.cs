using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.AgenticCommerce.Models;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;

namespace CrestApps.OrchardCore.AgenticCommerce.Core.Services;

/// <summary>
/// What became of an agent checkout's payment.
/// </summary>
public sealed partial class AgentCheckoutService
{
    // Blocked on the payment, with a reason: the payment was declined and the checkout is still open. A buyer who was sent to
    // the store's own checkout can pay there, so nothing changed for them, and one blocked on another step still has to finish
    // it there: both keep the link.
    private static bool HasPaymentFailed(AgentCheckout checkout, CheckoutCompletionResult completion)
        => completion.Status is CheckoutCompletionStatus.Failed or CheckoutCompletionStatus.Canceled ||
            (completion is { Status: CheckoutCompletionStatus.Blocked, BlockingStepKey: CheckoutConstants.PaymentStepKey } &&
                !string.IsNullOrEmpty(completion.ErrorMessage) &&
                !AgentSiteUrls.IsHandoffUrl(checkout.EscalationUrl));

    // Asks what became of the payment of a store checkout. Returns whether that settles it for now: the checkout is complete, or
    // its payment is still with the provider.
    private async Task<bool> RefreshPaymentAsync(AgentCheckout checkout, CheckoutSession session, CancellationToken cancellationToken)
    {
        var isBeingPaid = session?.Status is CheckoutSessionStatus.AwaitingProvider or CheckoutSessionStatus.PaymentPending;

        if (!isBeingPaid && !IsAtBankNoMore(checkout, session))
        {
            return false;
        }

        var completion = await _engine.TryCompleteAsync(session.SessionId, cancellationToken);

        if (completion.IsCompleted)
        {
            MarkCompleted(checkout);

            return true;
        }

        if (HasPaymentFailed(checkout, completion))
        {
            checkout.PaymentMessage = AgentCheckoutMessage.Error(AgentMessageCodes.PaymentFailed, AgentCheckoutFields.Payment, completion.ErrorMessage ?? S["The payment failed."]);
            checkout.EscalationUrl = null;
            checkout.Authentication = null;
        }

        return isBeingPaid;
    }

    // The buyer was sent to their bank's page, and the checkout waits for its buyer again: their own page or the sweep heard
    // first that the payment was declined, and the agent still has the link. One whose agent runs 3-D Secure itself waits for
    // the agent.
    private static bool IsAtBankNoMore(AgentCheckout checkout, CheckoutSession session)
        => session?.Status == CheckoutSessionStatus.Pending &&
            checkout.Authentication is null &&
            !string.IsNullOrEmpty(checkout.EscalationUrl) &&
            !AgentSiteUrls.IsHandoffUrl(checkout.EscalationUrl);
}
