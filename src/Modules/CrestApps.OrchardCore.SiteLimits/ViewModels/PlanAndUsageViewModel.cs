namespace CrestApps.OrchardCore.SiteLimits.ViewModels;

/// <summary>
/// The plan of the site and what is used of it.
/// </summary>
public class PlanAndUsageViewModel
{
    /// <summary>
    /// Gets or sets a value indicating whether the site has a plan.
    /// </summary>
    public bool HasPlan { get; set; }

    /// <summary>
    /// Gets or sets the name of the plan.
    /// </summary>
    public string PlanName { get; set; }

    /// <summary>
    /// Gets or sets what the site uses.
    /// </summary>
    public IList<SiteUsageViewModel> Usages { get; set; } = [];
}
