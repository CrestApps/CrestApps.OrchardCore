namespace CrestApps.OrchardCore.Subscriptions.Models;

/// <summary>
/// What a change of plan costs and does, shown before the subscriber agrees to it.
/// </summary>
public sealed class SubscriptionPlanChangeQuote
{
    /// <summary>
    /// Gets or sets why the change can't be made, or <see cref="SubscriptionPlanChangeProblem.None"/>.
    /// </summary>
    public SubscriptionPlanChangeProblem Problem { get; set; }

    /// <summary>
    /// Gets or sets the new plan.
    /// </summary>
    public SubscriptionPlanOffer Offer { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the change waits for the end of the paid period. It does when the subscriber
    /// would otherwise be owed money.
    /// </summary>
    public bool AtPeriodEnd { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the agreement is in its free trial, which goes on.
    /// </summary>
    public bool InTrial { get; set; }

    /// <summary>
    /// Gets or sets the UTC time the change takes effect.
    /// </summary>
    public DateTime EffectiveUtc { get; set; }

    /// <summary>
    /// Gets or sets the UTC time the new amount is billed for a full cycle next.
    /// </summary>
    public DateTime NextBillingUtc { get; set; }

    /// <summary>
    /// Gets or sets what the new plan costs for the time it is charged for today.
    /// </summary>
    public decimal Charge { get; set; }

    /// <summary>
    /// Gets or sets what is given back for the time already paid for.
    /// </summary>
    public decimal Credit { get; set; }

    /// <summary>
    /// Gets or sets what is paid today.
    /// </summary>
    public decimal DueNow { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether what is due today is added to the customer's balance instead of taken from a
    /// payment method.
    /// </summary>
    public bool IsInvoiced { get; set; }

    /// <summary>
    /// Gets or sets what is different with the new plan.
    /// </summary>
    public IReadOnlyList<SubscriptionPlanChangeNote> Notes { get; set; } = [];

    /// <summary>
    /// Gets or sets the signed token that stands for what was shown. Passing it back makes exactly this change.
    /// </summary>
    public string Token { get; set; }
}
