using CrestApps.Core.Services;
using CrestApps.OrchardCore.SiteResources.Drivers;
using CrestApps.OrchardCore.SiteResources.Endpoints;
using CrestApps.OrchardCore.SiteResources.Filters;
using CrestApps.OrchardCore.SiteResources.Handlers;
using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.SiteResources.Navigation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.SiteResources;

/// <summary>
/// Keeps the site resources, serves them and adds them to pages. It holds their editor as well, which other modules
/// show, but no admin page.
/// </summary>
[Feature(SiteResourcesConstants.Features.Core)]
public sealed class CoreStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddSiteResourcesCore();

        services
            .AddScoped<ICatalogEntryHandler<SiteResource>, SiteResourceHandler>()
            .AddDisplayDriver<SiteResource, SiteResourceEditorDisplayDriver>();

        // Adds the global resources to every page and lets templates ask for the on-demand ones by name.
        services.Configure<MvcOptions>(options => options.Filters.Add<SiteResourcesFilter>());

        services.AddPermissionProvider<SiteResourcesPermissionsProvider>();
    }

    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        // The served resources. A front-end resource is public; the address carries its version, so browsers keep it
        // until it changes.
        routes.MapGet("/" + SiteResourcesConstants.RoutePrefix + "/{fileName}", SiteResourceEndpoint.HandleAsync)
            .WithName("SiteResource");
    }
}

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
