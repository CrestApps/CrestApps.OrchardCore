using CrestApps.OrchardCore.Payments.Models;

namespace CrestApps.OrchardCore.Subscriptions.Models;

/// <summary>
/// A change of plan that an agreement is going through: what it becomes, what it costs today, and when it takes effect.
/// It is recorded before the payment provider is asked, so a process that stops in between never loses it.
/// </summary>
public sealed class SubscriptionPlanChange
{
    /// <summary>
    /// Gets or sets the identifier of the change. The payment provider keeps it with its own record of the agreement.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets how far the change has come.
    /// </summary>
    public SubscriptionPlanChangeState State { get; set; }

    /// <summary>
    /// Gets or sets the content item of the new plan.
    /// </summary>
    public string PlanId { get; set; }

    /// <summary>
    /// Gets or sets the version of the new plan that was agreed to.
    /// </summary>
    public string PlanVersionId { get; set; }

    /// <summary>
    /// Gets or sets the price that was chosen, for a plan that lists several.
    /// </summary>
    public string PriceId { get; set; }

    /// <summary>
    /// Gets or sets how many of the plan are billed each cycle.
    /// </summary>
    public int Quantity { get; set; } = 1;

    /// <summary>
    /// Gets or sets the name of the new plan as the customer saw it.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets what each cycle bills, in major currency units.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Gets or sets how many intervals one billing cycle lasts.
    /// </summary>
    public int BillingDuration { get; set; } = 1;

    /// <summary>
    /// Gets or sets the interval the new plan is billed on.
    /// </summary>
    public DurationType DurationType { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the change waits for the end of the paid period.
    /// </summary>
    public bool AtPeriodEnd { get; set; }

    /// <summary>
    /// Gets or sets the UTC time the change takes effect.
    /// </summary>
    public DateTime EffectiveUtc { get; set; }

    /// <summary>
    /// Gets or sets the UTC time the charge of today is worked out from.
    /// </summary>
    public DateTime ProrationUtc { get; set; }

    /// <summary>
    /// Gets or sets what was given back for the time already paid for.
    /// </summary>
    public decimal Credit { get; set; }

    /// <summary>
    /// Gets or sets what the change charges today.
    /// </summary>
    public decimal DueNow { get; set; }

    /// <summary>
    /// Gets or sets what the new plan grants, as the version that was agreed to says.
    /// </summary>
    public IList<SubscriptionEntitlement> Entitlements { get; init; } = [];

    /// <summary>
    /// Gets or sets the kinds of entitlement that come from a plan. The agreement loses those of its old plan, and keeps
    /// every other kind.
    /// </summary>
    public IList<string> ReplacedKinds { get; init; } = [];

    /// <summary>
    /// Gets or sets the UTC time the change was asked for.
    /// </summary>
    public DateTime RequestedUtc { get; set; }

    /// <summary>
    /// Gets or sets the user who asked for it.
    /// </summary>
    public string RequestedBy { get; set; }
}
