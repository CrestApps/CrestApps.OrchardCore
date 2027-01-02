using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Navigation;

/// <summary>
/// Reports &gt; Professional services insights, for people who may see the professional services KPIs, and Settings &gt; Professional services analytics.
/// </summary>
internal sealed class ProfessionalServicesAnalyticsAdminMenu : AdminNavigationProvider
{
    private static readonly RouteValueDictionary _settingsRouteValues = new()
    {
        { "area", "OrchardCore.Settings" },
        { "groupId", ProfessionalServicesAnalyticsConstants.SettingsGroupId },
    };

    internal readonly IStringLocalizer S;

    public ProfessionalServicesAnalyticsAdminMenu(IStringLocalizer<ProfessionalServicesAnalyticsAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder
            .Add(S["Reports"], "after.40", reports => reports
                .Add(S["Professional services insights"], S["Professional services insights"].PrefixPosition(), insights => insights
                    .AddClass("professional-services-insights")
                    .Id("professionalServicesInsights")
                    .Action("Index", "ProfessionalServicesInsights", ProfessionalServicesAnalyticsConstants.Feature)
                    .Permission(ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesAnalytics)
                    .LocalNav()))
            .Add(S["Settings"], settings => settings
                .Add(S["Professional services analytics"], S["Professional services analytics"].PrefixPosition(), analytics => analytics
                    .Id("professionalServicesAnalyticsSettings")
                    .Action("Index", "Admin", _settingsRouteValues)
                    .Permission(ProfessionalServicesAnalyticsPermissions.ManageProfessionalServicesAnalyticsSettings)
                    .LocalNav()));

        return ValueTask.CompletedTask;
    }
}
