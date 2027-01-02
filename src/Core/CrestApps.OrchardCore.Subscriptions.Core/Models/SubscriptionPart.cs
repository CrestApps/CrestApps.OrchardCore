using CrestApps.OrchardCore.Payments.Models;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Subscriptions.Core.Models;

/// <summary>
/// Represents subscription billing configuration attached to a subscription content item.
/// </summary>
public sealed class SubscriptionPart : ContentPart
{
    /// <summary>
    /// Gets or sets the line item description for the initial one-time amount.
    /// </summary>
    public string InitialAmountDescription { get; set; }

    /// <summary>
    /// Gets or sets the one-time amount charged when the subscription starts.
    /// </summary>
    public decimal? InitialAmount { get; set; }

    /// <summary>
    /// Gets or sets the number of <see cref="DurationType"/> units in one billing cycle.
    /// </summary>
    public int BillingDuration { get; set; }

    /// <summary>
    /// Gets or sets the unit used with <see cref="BillingDuration"/> to define the billing cycle length.
    /// </summary>
    public DurationType DurationType { get; set; }

    /// <summary>
    /// Gets or sets the maximum number of billing cycles to process before the subscription ends.
    /// </summary>
    public int? BillingCycleLimit { get; set; }

    /// <summary>
    /// Gets or sets the number of days to delay the first recurring subscription payment.
    /// </summary>
    public int? SubscriptionDayDelay { get; set; }

    /// <summary>
    /// Gets or sets an optional free trial, in days, before the first cycle is billed.
    /// </summary>
    /// <remarks>
    /// A trial is not the same as <see cref="SubscriptionDayDelay"/>. A delayed start postpones the
    /// agreement itself; a trial establishes it now, with a payment method attached, and simply does not
    /// charge until the trial ends. That is what lets a trial convert into a paying subscriber without
    /// asking them to come back and buy again.
    /// </remarks>
    public int? TrialDays { get; set; }

    /// <summary>
    /// Gets or sets the sort position for displaying the subscription.
    /// </summary>
    public int? Sort { get; set; }

    /// <summary>
    /// Gets or sets the name of the group of plans a subscriber can change between. Without one, a subscriber can only
    /// change to another price of the same plan.
    /// </summary>
    public string PlanGroup { get; set; }

    /// <summary>
    /// Gets or sets the example price a recipe gave the plan, or <see langword="null"/>. While the plan still sells at it,
    /// its price is not decided, and a payment for real money is refused.
    /// </summary>
    public decimal? PlaceholderPrice { get; set; }
}
