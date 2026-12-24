using CrestApps.OrchardCore.Seo.Services;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Seo.Navigation;

/// <summary>
/// Content › SEO (the overview and the audited pages), and Settings › Search › Search Engine Optimization › Advanced
/// SEO, beside Orchard Core's Robots settings.
/// </summary>
public sealed class AdvancedSeoAdminMenu : AdminNavigationProvider
{
    private static readonly RouteValueDictionary _settingsRouteValues = new()
    {
        { "area", "OrchardCore.Settings" },
        { "groupId", StructuredDataConstants.SettingsGroupId },
    };

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AdvancedSeoAdminMenu"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AdvancedSeoAdminMenu(IStringLocalizer<AdvancedSeoAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        // The id and position are Orchard's Contents menu's, so the items merge with it.
        builder.Add(S["Content"], NavigationConstants.AdminMenuContentPosition, content => content
            .AddClass("content")
            .Id("content")
            .Add(S["SEO"], S["SEO"].PrefixPosition(), seo => seo
                .Id("seoReports")
                .Permission(AdvancedSeoPermissionsProvider.ViewSeoReports)
                .Add(S["Overview"], S["Overview"].PrefixPosition("1"), overview => overview
                    .Id("seoOverview")
                    .Action("Overview", "SeoAdmin", "CrestApps.OrchardCore.Seo")
                    .Permission(AdvancedSeoPermissionsProvider.ViewSeoReports)
                    .LocalNav())
                .Add(S["Pages"], S["Pages"].PrefixPosition("2"), pages => pages
                    .Id("seoPages")
                    .Action("Pages", "SeoAdmin", "CrestApps.OrchardCore.Seo")
                    .Permission(AdvancedSeoPermissionsProvider.ViewSeoReports)
                    .LocalNav())));

        builder
            .Add(S["Settings"], settings => settings
                .Add(S["Search"], S["Search"].PrefixPosition(), search => search
                    .Add(S["Search engine optimization"], S["Search engine optimization"].PrefixPosition(), seo => seo
                        .AddClass("seo")
                        .Id("seo")
                        .Add(S["Advanced SEO"], S["Advanced SEO"].PrefixPosition(), advancedSeo => advancedSeo
                            .Id("advancedSeoSettings")
                            .Action("Index", "Admin", _settingsRouteValues)
                            .Permission(AdvancedSeoPermissionsProvider.ManageAdvancedSeoSettings)
                            .LocalNav()
                        )
                    )
                )
            );

        return ValueTask.CompletedTask;
    }
}
