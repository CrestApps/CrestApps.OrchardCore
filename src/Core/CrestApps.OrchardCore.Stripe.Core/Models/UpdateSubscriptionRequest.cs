namespace CrestApps.OrchardCore.Stripe.Core.Models;

/// <summary>
/// Represents a request to change what a Stripe subscription bills.
/// </summary>
public sealed class UpdateSubscriptionRequest : StripeWriteRequest
{
    /// <summary>
    /// Gets or sets the Stripe subscription identifier.
    /// </summary>
    public string SubscriptionId { get; set; }

    /// <summary>
    /// Gets or sets the new quantity for the subscription's single item.
    /// </summary>
    public int Quantity { get; set; } = 1;

    /// <summary>
    /// Gets or sets the replacement price, defined inline so any amount can be billed.
    /// </summary>
    public SubscriptionInlinePrice Price { get; set; }

    /// <summary>
    /// Gets or sets Stripe's proration behavior: <c>create_prorations</c>, <c>none</c>, or
    /// <c>always_invoice</c>.
    /// </summary>
    public string ProrationBehavior { get; set; } = "create_prorations";

    /// <summary>
    /// Gets or sets the moment the change is prorated from.
    /// </summary>
    public DateTime? ProrationUtc { get; set; }

    /// <summary>
    /// Gets or sets when the changed subscription bills for the first time, when that is later than now. Stripe keeps the
    /// time until then free, as it does in a trial, so it must already be paid for.
    /// </summary>
    public DateTime? FirstBillingUtc { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether Stripe refuses the change when its invoice can't be paid.
    /// </summary>
    public bool RequiresPayment { get; set; }

    /// <summary>
    /// Gets or sets the metadata to add to the subscription.
    /// </summary>
    public Dictionary<string, string> Metadata { get; set; }
}
