using CrestApps.OrchardCore.ThemeDesigner.Drivers;
using CrestApps.OrchardCore.ThemeDesigner.Filters;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using LayersPermissions = OrchardCore.Layers.Permissions;

namespace CrestApps.OrchardCore.ThemeDesigner;

/// <summary>
/// Adds layers and widgets to the profiles. Orchard Core's Layers renders those of the site next to them, without its own
/// pages unless that feature is on too.
/// </summary>
[Feature(ThemeDesignerConstants.Features.Layers)]
public sealed class LayersStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<ThemeLayers>();
        services.AddScoped<ThemeWidgets>();
        services.AddScoped<ThemeZones>();
        services.AddScoped<IThemeProfileItemHandler, ThemeLayerHandler>();
        services.AddScoped<IThemeProfileItemHandler, ThemeWidgetHandler>();
        services.AddDisplayDriver<ThemeProfileItem, ThemeLayerItemDisplayDriver>();
        services.AddDisplayDriver<ThemeProfileItem, ThemeWidgetItemDisplayDriver>();
        services.AddDisplayDriver<ThemeProfileItemRow, ThemeLayerRowDisplayDriver>();
        services.AddDisplayDriver<ThemeProfileItemRow, ThemeWidgetRowDisplayDriver>();
        services.Configure<MvcOptions>(options => options.Filters.Add<ThemeProfileWidgetFilter>());

        services
            .AddOptions<ThemeProfileItemOptions>()
            .Configure<IStringLocalizer<LayersStartup>>(AddSources);
    }

    internal static void AddSources(ThemeProfileItemOptions options, IStringLocalizer S)
    {
        options.AddSource(ThemeProfileItemKinds.Layer, source =>
        {
            source.DisplayName = S["Layer"];
            source.PluralName = S["Layers"];
            source.Description = S["Says when the widgets in it show: on every page, on some pages, or to some people."];
            source.Icon = "fa-solid fa-layer-group";
            source.Order = 50;
            source.IsEditedInSteps = true;
            source.Permissions = [LayersPermissions.ManageLayers];
        });
        options.AddSource(ThemeProfileItemKinds.Widget, source =>
        {
            source.DisplayName = S["Widget"];
            source.PluralName = S["Widgets"];
            source.Description = S["A piece of content, such as a banner or a list of links, in a zone of the layout. Its layer says when it shows."];
            source.Icon = "fa-solid fa-shapes";
            source.Order = 60;
            source.HasUniqueNames = false;
            source.Permissions = [LayersPermissions.ManageLayers];
        });
    }
}

/// <summary>
/// Lets the page of the layers point to Orchard Core's page of the widgets that show with every profile.
/// </summary>
[Feature(ThemeDesignerConstants.Features.Layers)]
[RequireFeatures(OrchardCoreFeatureIds.Layers)]
public sealed class SiteLayersStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.Configure<ThemeLayersOptions>(options => options.HasSiteLayersPage = true);
}
