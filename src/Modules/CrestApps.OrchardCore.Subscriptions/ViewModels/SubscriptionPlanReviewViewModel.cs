using CrestApps.OrchardCore.Subscriptions.Models;

namespace CrestApps.OrchardCore.Subscriptions.ViewModels;

/// <summary>
/// What another plan costs and changes, to agree to.
/// </summary>
public class SubscriptionPlanReviewViewModel
{
    /// <summary>
    /// Gets or sets the subscription.
    /// </summary>
    public Subscription Subscription { get; set; }

    /// <summary>
    /// Gets or sets what was worked out.
    /// </summary>
    public SubscriptionPlanChangeQuote Quote { get; set; }

    /// <summary>
    /// Gets or sets the address that makes the change.
    /// </summary>
    public string ChangeUrl { get; set; }

    /// <summary>
    /// Gets or sets the address of the page with the plans.
    /// </summary>
    public string BackUrl { get; set; }

    /// <summary>
    /// Gets or sets whether staff look at the subscription of somebody else.
    /// </summary>
    public bool IsStaff { get; set; }
}
