namespace CrestApps.OrchardCore.Stripe.Core.Models;

/// <summary>
/// Represents a request to bill a Stripe subscription to another payment method from now on, and to try its unpaid invoice
/// again with it.
/// </summary>
public sealed class ChangeSubscriptionPaymentMethodRequest : StripeWriteRequest
{
    /// <summary>
    /// Gets or sets the Stripe subscription identifier.
    /// </summary>
    public string SubscriptionId { get; set; }

    /// <summary>
    /// Gets or sets the payment method, which has to belong to the customer of the subscription.
    /// </summary>
    public string PaymentMethodId { get; set; }
}
