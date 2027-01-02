using CrestApps.OrchardCore.Subscriptions.Models;

namespace CrestApps.OrchardCore.Subscriptions.ViewModels;

/// <summary>
/// One plan, at one price, a subscription can be changed to.
/// </summary>
public class SubscriptionPlanChoiceViewModel
{
    /// <summary>
    /// Gets or sets the plan and its price.
    /// </summary>
    public SubscriptionPlanOffer Offer { get; set; }

    /// <summary>
    /// Gets or sets the address of the page that says what the change costs.
    /// </summary>
    public string ReviewUrl { get; set; }
}
