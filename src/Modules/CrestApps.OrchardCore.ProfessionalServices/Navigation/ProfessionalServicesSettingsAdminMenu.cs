using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.ProfessionalServices.Navigation;

/// <summary>
/// Settings > Professional services, the only menu item the Professional Services module adds: every Professional Services feature keeps its own module's menu.
/// </summary>
internal sealed class ProfessionalServicesSettingsAdminMenu : AdminNavigationProvider
{
    private static readonly RouteValueDictionary _routeValues = new()
    {
        { "area", "OrchardCore.Settings" },
        { "groupId", ProfessionalServicesConstants.SettingsGroupId },
    };

    internal readonly IStringLocalizer S;

    public ProfessionalServicesSettingsAdminMenu(IStringLocalizer<ProfessionalServicesSettingsAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder.Add(S["Settings"], settings => settings
            .Add(S["Professional services"], S["Professional services"].PrefixPosition(), services => services
                .Id("professionalServicesSettings")
                .Action("Index", "Admin", _routeValues)
                .Permission(ProfessionalServicesPermissions.ManageProfessionalServicesSettings)
                .LocalNav()));

        return ValueTask.CompletedTask;
    }
}
