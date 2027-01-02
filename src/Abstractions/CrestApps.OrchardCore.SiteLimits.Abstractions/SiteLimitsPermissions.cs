using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.SiteLimits;

/// <summary>
/// The permissions of Site Limits.
/// </summary>
public static class SiteLimitsPermissions
{
    /// <summary>
    /// See the plan of the site, its limits and what is used of them.
    /// </summary>
    public static readonly Permission ViewPlanAndUsage = new("ViewPlanAndUsage", LocalizationSource.Create("View the plan and usage of the site", typeof(SiteLimitsPermissions)));
}
