using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.ResourcePlanning.Navigation;

/// <summary>
/// Adds the Resource Planning board, Allocations and Capacity Profiles to the Workforce menu (decision D-16: resource planning is a work queue of
/// Workforce), and the resource planning defaults under Settings.
/// </summary>
internal sealed class ResourcePlanningAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    public ResourcePlanningAdminMenu(IStringLocalizer<ResourcePlanningAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder.Add(S["Workforce"], workforce => workforce
            .Add(S["Resource planning"], S["Resource planning"].PrefixPosition("39"), board => board
                .Id("resourcePlanningBoard")
                .Action("Index", "ResourcePlanning", ResourcePlanningConstants.Features.ResourcePlanning)
                .Permission(ResourcePlanningPermissions.ViewResourcePlans)
                .LocalNav())
            .Add(S["Allocations"], S["Allocations"].PrefixPosition("40"), allocations => allocations
                .Id("resourcePlanningAllocations")
                .Action("Index", "Allocations", ResourcePlanningConstants.Features.ResourcePlanning)
                .Permission(ResourcePlanningPermissions.ViewResourcePlans)
                .LocalNav())
            .Add(S["Capacity profiles"], S["Capacity profiles"].PrefixPosition("41"), profiles => profiles
                .Id("resourcePlanningCapacityProfiles")
                .Action("Index", "CapacityProfiles", ResourcePlanningConstants.Features.ResourcePlanning)
                .Permission(ResourcePlanningPermissions.ManageCapacityProfiles)
                .LocalNav()));

        builder.Add(S["Settings"], settings => settings
            .Add(S["Resource planning"], S["Resource planning"].PrefixPosition(), planning => planning
                .Id("resourcePlanningSettings")
                .Action("Index", "Admin", new RouteValueDictionary { { "area", "OrchardCore.Settings" }, { "groupId", ResourcePlanningConstants.SettingsGroupId } })
                .Permission(ResourcePlanningPermissions.ManageCapacityProfiles)
                .LocalNav()));

        return ValueTask.CompletedTask;
    }
}
