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
}
