using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ThemeDesigner;

/// <summary>
/// Lets the pages point to Orchard Core's page of the widgets that show with every profile.
/// </summary>
[Feature(ThemeDesignerFeatures.Layers)]
[RequireFeatures(OrchardCoreFeatureIds.Layers)]
public sealed class SiteWidgetsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.Configure<ThemeSiteWidgetsOptions>(options => options.HasSiteWidgetsPage = true);
}
