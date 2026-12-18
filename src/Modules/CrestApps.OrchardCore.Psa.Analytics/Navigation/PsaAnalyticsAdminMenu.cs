using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Psa.Analytics.Navigation;

/// <summary>
/// Reports &gt; PSA insights, for people who may see the PSA KPIs, and Settings &gt; PSA analytics.
/// </summary>
internal sealed class PsaAnalyticsAdminMenu : AdminNavigationProvider
{
    private static readonly RouteValueDictionary _settingsRouteValues = new()
    {
        { "area", "OrchardCore.Settings" },
        { "groupId", PsaAnalyticsConstants.SettingsGroupId },
    };

    internal readonly IStringLocalizer S;

    public PsaAnalyticsAdminMenu(IStringLocalizer<PsaAnalyticsAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder
            .Add(S["Reports"], "after.40", reports => reports
                .Add(S["PSA insights"], S["PSA insights"].PrefixPosition(), insights => insights
                    .AddClass("psa-insights")
                    .Id("psaInsights")
                    .Action("Index", "PsaInsights", PsaAnalyticsConstants.Feature)
                    .Permission(PsaAnalyticsPermissions.ViewPsaAnalytics)
                    .LocalNav()))
            .Add(S["Settings"], settings => settings
                .Add(S["PSA analytics"], S["PSA analytics"].PrefixPosition(), analytics => analytics
                    .Id("psaAnalyticsSettings")
                    .Action("Index", "Admin", _settingsRouteValues)
                    .Permission(PsaAnalyticsPermissions.ManagePsaAnalyticsSettings)
                    .LocalNav()));

        return ValueTask.CompletedTask;
    }
}
