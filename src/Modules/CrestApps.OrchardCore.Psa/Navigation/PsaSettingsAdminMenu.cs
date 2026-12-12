using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Psa.Navigation;

/// <summary>
/// Settings > PSA, the only menu item the PSA module adds: every PSA feature keeps its own module's menu.
/// </summary>
internal sealed class PsaSettingsAdminMenu : AdminNavigationProvider
{
    private static readonly RouteValueDictionary _routeValues = new()
    {
        { "area", "OrchardCore.Settings" },
        { "groupId", PsaConstants.SettingsGroupId },
    };

    internal readonly IStringLocalizer S;

    public PsaSettingsAdminMenu(IStringLocalizer<PsaSettingsAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder.Add(S["Settings"], settings => settings
            .Add(S["PSA"], S["PSA"].PrefixPosition(), psa => psa
                .Id("psaSettings")
                .Action("Index", "Admin", _routeValues)
                .Permission(PsaPermissions.ManagePsaSettings)
                .LocalNav()));

        return ValueTask.CompletedTask;
    }
}
