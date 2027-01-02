using CrestApps.OrchardCore.Payments.Models;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Subscriptions.Models;

/// <summary>
/// One plan, at one of its prices, that an agreement is on or can be changed to.
/// </summary>
public sealed class SubscriptionPlanOffer
{
    /// <summary>
    /// Gets or sets the plan.
    /// </summary>
    public ContentItem Plan { get; set; }

    /// <summary>
    /// Gets or sets the price, for a plan that lists several.
    /// </summary>
    public string PriceId { get; set; }

    /// <summary>
    /// Gets or sets the name of the plan, with the name of the price when there are several.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets how many of the plan are billed each cycle.
    /// </summary>
    public int Quantity { get; set; } = 1;

    /// <summary>
    /// Gets or sets what one cycle costs, in major currency units.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Gets or sets the currency.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets how many intervals one billing cycle lasts.
    /// </summary>
    public int BillingDuration { get; set; } = 1;

    /// <summary>
    /// Gets or sets the interval.
    /// </summary>
    public DurationType DurationType { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the agreement is on this plan and price now.
    /// </summary>
    public bool IsCurrent { get; set; }
}
