using CrestApps.OrchardCore.Subscriptions.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Subscriptions.ViewModels;

/// <summary>
/// A page where staff change the plan of a subscription.
/// </summary>
public class SubscriptionAgreementPlanViewModel
{
    /// <summary>
    /// Gets or sets the subscription.
    /// </summary>
    public Subscription Subscription { get; set; }

    /// <summary>
    /// Gets or sets the page.
    /// </summary>
    [BindNever]
    public IShape Content { get; set; }
}
