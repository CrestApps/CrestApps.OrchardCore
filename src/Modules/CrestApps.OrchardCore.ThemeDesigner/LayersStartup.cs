using CrestApps.OrchardCore.ThemeDesigner.Drivers;
using CrestApps.OrchardCore.ThemeDesigner.Filters;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Navigation;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using LayersPermissions = OrchardCore.Layers.Permissions;

namespace CrestApps.OrchardCore.ThemeDesigner;

/// <summary>
/// Adds widgets to the profiles, and a page for the site's layers they are in. Orchard Core's Layers renders the widgets
/// the site has of its own next to them, without its own pages unless that feature is on too.
/// </summary>
[Feature(ThemeDesignerConstants.Features.Layers)]
public sealed class LayersStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<ThemeLayers>();
        services.AddScoped<ThemeWidgets>();
        services.AddScoped<ThemeZones>();
        services.AddScoped<IThemeProfileItemHandler, ThemeWidgetHandler>();
        services.AddDisplayDriver<ThemeProfileItem, ThemeWidgetItemDisplayDriver>();
        services.AddDisplayDriver<ThemeProfileItemRow, ThemeWidgetRowDisplayDriver>();
        services.AddDisplayDriver<ThemeLayer, ThemeLayerDisplayDriver>();
        services.AddNavigationProvider<ThemeLayersAdminMenu>();
        services.Configure<MvcOptions>(options => options.Filters.Add<ThemeProfileWidgetFilter>());

        services
            .AddOptions<ThemeProfileItemOptions>()
            .Configure<IStringLocalizer<LayersStartup>>(AddSources);
    }

    internal static void AddSources(ThemeProfileItemOptions options, IStringLocalizer S)
    {
        options.AddSource(ThemeProfileItemKinds.Widget, source =>
        {
            source.DisplayName = S["Widget"];
            source.PluralName = S["Widgets"];
            source.Description = S["A piece of content, such as a banner or a list of links, in a zone of the layout. Its layer says when it shows."];
            source.Icon = "fa-solid fa-shapes";
            source.Order = 50;
            source.HasUniqueNames = false;
            source.Permissions = [LayersPermissions.ManageLayers];
        });
    }
}

/// <summary>
/// Lets the pages point to Orchard Core's page of the widgets that show with every profile.
/// </summary>
[Feature(ThemeDesignerConstants.Features.Layers)]
[RequireFeatures(OrchardCoreFeatureIds.Layers)]
public sealed class SiteWidgetsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.Configure<ThemeSiteWidgetsOptions>(options => options.HasSiteWidgetsPage = true);
}
