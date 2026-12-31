using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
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

    // The buyer was sent to their bank's page, and the checkout waits for its buyer again: their own page or the sweep heard
    // first that the payment was declined, and the agent still has the link. One whose agent runs 3-D Secure itself waits for
    // the agent.
    private static bool IsAtBankNoMore(AgentCheckout checkout, CheckoutSession session)
        => session?.Status == CheckoutSessionStatus.Pending &&
            checkout.Authentication is null &&
            !string.IsNullOrEmpty(checkout.EscalationUrl) &&
            !AgentSiteUrls.IsHandoffUrl(checkout.EscalationUrl);
}
