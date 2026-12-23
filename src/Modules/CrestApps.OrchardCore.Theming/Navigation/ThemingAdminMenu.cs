using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Theming.Navigation;

/// <summary>
/// Adds Design › Site theme › Color schemes and Logo and site name to the admin menu.
/// </summary>
internal sealed class ThemingAdminMenu : AdminNavigationProvider
{
    private static readonly RouteValueDictionary _brandingRouteValues = new()
    {
        { "area", "OrchardCore.Settings" },
        { "groupId", ThemingConstants.BrandingSettingsGroupId },
    };

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ThemingAdminMenu"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ThemingAdminMenu(IStringLocalizer<ThemingAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder
            .Add(S["Design"], NavigationConstants.AdminMenuDesignPosition, design => design
                .Add(S["Site theme"], S["Site theme"].PrefixPosition(), theme => theme
                    .Id("siteTheme")
                    .Add(S["Color schemes"], S["Color schemes"].PrefixPosition(), schemes => schemes
                        .Id("themeSchemes")
                        .Action("Index", "Schemes", ThemingConstants.Features.Area)
                        .Permission(ThemingPermissions.ManageSiteTheme)
                        .LocalNav()
                    )
                    .Add(S["Logo and site name"], S["Logo and site name"].PrefixPosition(), branding => branding
                        .Id("themeBranding")
                        .Action("Index", "Admin", _brandingRouteValues)
                        .Permission(ThemingPermissions.ManageSiteTheme)
                        .LocalNav()
                    )
                )
            );

        return ValueTask.CompletedTask;
    }
}
