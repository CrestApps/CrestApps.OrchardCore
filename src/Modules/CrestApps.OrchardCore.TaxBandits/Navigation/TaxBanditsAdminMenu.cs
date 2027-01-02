using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.TaxBandits.Navigation;

/// <summary>
/// Adds Settings › TaxBandits.
/// </summary>
internal sealed class TaxBanditsAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    public TaxBanditsAdminMenu(IStringLocalizer<TaxBanditsAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder
            .Add(S["Settings"], settings => settings
                .Add(S["TaxBandits"], S["TaxBandits"].PrefixPosition(), taxBandits => taxBandits
                    .Id("taxBanditsSettings")
                    .Action("Index", "Admin", new RouteValueDictionary { { "area", "OrchardCore.Settings" }, { "groupId", TaxBanditsConstants.SettingsGroupId } })
                    .Permission(TaxBanditsPermissions.ManageTaxBanditsSettings)
                    .LocalNav()));

        return ValueTask.CompletedTask;
    }
}
