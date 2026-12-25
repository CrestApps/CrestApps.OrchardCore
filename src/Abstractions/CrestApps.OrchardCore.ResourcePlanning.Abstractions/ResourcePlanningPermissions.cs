using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ResourcePlanning;

/// <summary>
/// The permissions of Resource Planning (plan M12 I).
/// </summary>
public static class ResourcePlanningPermissions
{
    /// <summary>
    /// Lets a user see the plans of every person.
    /// </summary>
    public static readonly Permission ViewAllResourcePlans = new("ViewAllResourcePlans", LocalizationSource.Create("View the resource plans of everyone", typeof(ResourcePlanningPermissions)));

    /// <summary>
    /// Lets a user book, move, confirm and release allocations of the people they may see.
    /// </summary>
    public static readonly Permission ManageAllocations = new("ManageAllocations", LocalizationSource.Create("Book and change allocations", typeof(ResourcePlanningPermissions)));

    /// <summary>
    /// Lets a user see the resource plans of the people they manage (their reports and the members of their teams).
    /// </summary>
    public static readonly Permission ViewResourcePlans = new("ViewResourcePlans", LocalizationSource.Create("View the resource plans of the people one manages", typeof(ResourcePlanningPermissions)), [ViewAllResourcePlans, ManageAllocations]);

    /// <summary>
    /// Lets a user book a hard allocation that takes a person over their capacity, with a reason.
    /// </summary>
    public static readonly Permission OverrideOverallocation = new("OverrideOverallocation", LocalizationSource.Create("Book confirmed hours over a person's capacity", typeof(ResourcePlanningPermissions)));

    /// <summary>
    /// Lets a user change people's capacity profiles: contracted hours, work days, shift patterns, holidays and
    /// utilization targets.
    /// </summary>
    public static readonly Permission ManageCapacityProfiles = new("ManageCapacityProfiles", LocalizationSource.Create("Manage capacity profiles", typeof(ResourcePlanningPermissions)));
}
