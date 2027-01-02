namespace CrestApps.OrchardCore.Stripe.Core.Models;

/// <summary>
/// What Stripe would invoice at once for a change to a subscription, in major currency units.
/// </summary>
public sealed class SubscriptionChangePreview
{
    /// <summary>
    /// Gets or sets what is charged.
    /// </summary>
    public decimal Charge { get; set; }

    /// <summary>
    /// Gets or sets what is given back for unused time, as a positive amount.
    /// </summary>
    public decimal Credit { get; set; }

    /// <summary>
    /// Gets or sets what is taken from the payment method.
    /// </summary>
    public decimal DueNow { get; set; }
}
