using CrestApps.OrchardCore.Subscriptions.Models;

namespace CrestApps.OrchardCore.Subscriptions.Services;

/// <summary>
/// An installment plan that has just completed, for <see cref="IInstallmentPlanEventHandler.CompletedAsync"/>.
/// </summary>
public sealed class InstallmentPlanCompletedContext
{
    /// <summary>
    /// Initializes a new instance of the <see cref="InstallmentPlanCompletedContext"/> class.
    /// </summary>
    /// <param name="plan">The plan.</param>
    public InstallmentPlanCompletedContext(InstallmentPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);

        Plan = plan;
    }

    /// <summary>
    /// Gets the plan, marked complete.
    /// </summary>
    public InstallmentPlan Plan { get; }

    /// <summary>
    /// Gets a value indicating whether every payment of the plan was received. A plan also completes when its open
    /// payments were canceled, which leaves what it pays for unpaid.
    /// </summary>
    public bool IsPaidInFull
        => Plan.Payments.Count > 0 && Plan.Payments.All(payment => payment.Status == InstallmentPaymentStatus.Paid);
}
