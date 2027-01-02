using CrestApps.OrchardCore.Subscriptions.Models;

namespace CrestApps.OrchardCore.Subscriptions.ViewModels;

/// <summary>
/// The plans a subscription can be changed to, or why it can't be changed now.
/// </summary>
public class SubscriptionPlanPickerViewModel
{
    /// <summary>
    /// Gets or sets the subscription.
    /// </summary>
    public Subscription Subscription { get; set; }

    /// <summary>
    /// Gets or sets why no other plan can be chosen now.
    /// </summary>
    public SubscriptionPlanChangeProblem Problem { get; set; }

    /// <summary>
    /// Gets or sets the plans, the present one included.
    /// </summary>
    public IReadOnlyList<SubscriptionPlanChoiceViewModel> Choices { get; set; } = [];

    /// <summary>
    /// Gets or sets the address that takes back a change that waits.
    /// </summary>
    public string KeepUrl { get; set; }

    /// <summary>
    /// Gets or sets the address of the page to go back to.
    /// </summary>
    public string BackUrl { get; set; }

    /// <summary>
    /// Gets or sets whether staff look at the subscription of somebody else.
    /// </summary>
    public bool IsStaff { get; set; }
}
