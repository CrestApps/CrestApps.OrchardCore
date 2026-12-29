using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;
using LayersPermissions = OrchardCore.Layers.Permissions;

namespace CrestApps.OrchardCore.ThemeDesigner.Navigation;

/// <summary>
/// Adds Design › Layers to the admin menu.
/// </summary>
internal sealed class ThemeLayersAdminMenu : AdminNavigationProvider
{
    private static readonly RouteValueDictionary _routeValues = new()
    {
        { "area", ThemeDesignerConstants.Features.ThemeDesigner },
        { "controller", "ThemeLayers" },
        { "action", "Index" },
    };

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ThemeLayersAdminMenu"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ThemeLayersAdminMenu(IStringLocalizer<ThemeLayersAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder
            .Add(S["Design"], design => design
                .Add(S["Layers"], S["Layers"].PrefixPosition(), layers => layers
                    .Id("layers")
                    .Permission(LayersPermissions.ManageLayers)
                    .Action(_routeValues)
                    .LocalNav()
                )
            );

        return ValueTask.CompletedTask;
    }
}
