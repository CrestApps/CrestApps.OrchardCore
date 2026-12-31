using CrestApps.OrchardCore.SiteResources.Drivers;
using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.SiteResources.Navigation;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.SiteResources;

/// <summary>
/// Design › Site resources: the admin pages that change the live resources.
/// </summary>
[Feature(SiteResourcesConstants.Features.SiteResources)]
public sealed class Startup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDisplayDriver<SiteResource, SiteResourceDisplayDriver>();
        services.AddNavigationProvider<SiteResourcesAdminMenu>();
    }
}
