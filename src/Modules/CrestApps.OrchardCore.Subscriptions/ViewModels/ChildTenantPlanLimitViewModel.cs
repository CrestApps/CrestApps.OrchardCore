namespace CrestApps.OrchardCore.Subscriptions.ViewModels;

/// <summary>
/// One limit of a plan.
/// </summary>
public class ChildTenantPlanLimitViewModel
{
    /// <summary>
    /// Gets or sets the kind of limit, such as <c>Staff</c>.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the limit.
    /// </summary>
    public long? Limit { get; set; }
}
