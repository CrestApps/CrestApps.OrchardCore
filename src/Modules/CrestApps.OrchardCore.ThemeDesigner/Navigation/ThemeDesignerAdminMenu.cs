using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.ThemeDesigner.Navigation;

/// <summary>
/// Adds Design › Appearance customizations to the admin menu, for users who may change any of what the page lists. A menu
/// item asks for every permission it names, so the check is made here.
/// </summary>
internal sealed class ThemeDesignerAdminMenu : AdminNavigationProvider
{
    private static readonly RouteValueDictionary _routeValues = new()
    {
        { "area", ThemeDesignerConstants.Features.ThemeDesigner },
        { "controller", "ThemeDesigner" },
        { "action", "Index" },
    };

    private readonly ThemeDesignAccess _access;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ThemeDesignerAdminMenu"/> class.
    /// </summary>
    /// <param name="access">What the user may change.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ThemeDesignerAdminMenu(
        ThemeDesignAccess access,
        IStringLocalizer<ThemeDesignerAdminMenu> stringLocalizer)
    {
        _access = access;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override async ValueTask BuildAsync(NavigationBuilder builder)
    {
        if (!await _access.CanDesignAsync())
        {
            return;
        }

        builder
            .Add(S["Design"], design => design
                .Add(S["Appearance customizations"], S["Appearance customizations"].PrefixPosition(), customizations => customizations
                    .Id("appearanceCustomizations")
                    .Action(_routeValues)
                    .LocalNav()
                )
            );
    }
}
