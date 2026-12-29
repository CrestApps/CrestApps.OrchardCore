using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.SiteResources;
using CrestApps.OrchardCore.SiteResources.Services;
using CrestApps.OrchardCore.ThemeDesigner.Deployments;
using CrestApps.OrchardCore.ThemeDesigner.Drivers;
using CrestApps.OrchardCore.ThemeDesigner.Endpoints;
using CrestApps.OrchardCore.ThemeDesigner.Filters;
using CrestApps.OrchardCore.ThemeDesigner.Indexes;
using CrestApps.OrchardCore.ThemeDesigner.Migrations;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Navigation;
using CrestApps.OrchardCore.ThemeDesigner.Recipes;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using CrestApps.OrchardCore.ThemeDesigner.Storage;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Implementation;
using OrchardCore.DynamicCache;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes;
using OrchardCore.Security.Permissions;
using YesSql.Indexes;
using LiquidPermissions = OrchardCore.Liquid.Permissions;

namespace CrestApps.OrchardCore.ThemeDesigner;

public sealed class Startup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(ThemeDesignerStorage.CollectionName));
        services
            .AddIndexProvider<ThemeProfileIndexProvider>()
            .AddIndexProvider<ThemeProfileVersionIndexProvider>()
            .AddIndexProvider<ThemeProfileItemVersionIndexProvider>()
            .AddDataMigration<ThemeProfileMigrations>();
        services.AddScoped<ThemeProfileStore>();
        services.AddScoped<ThemeDesignAccess>();
        services.AddScoped<ThemeSiteItems>();
        services.AddScoped<ThemeDesignChecks>();
        services.AddScoped<ThemeProfileEditor>();
        services.AddSingleton<ThemePublishedProfileMonitor>();
        services.AddScoped<IThemeProfileContext, ThemeProfileContext>();
        services.AddScoped<IThemeProfileManager, ThemeProfileManager>();
        services.AddScoped<IThemeProfileItemManager, ThemeProfileItemManager>();
        services.AddScoped<ThemeProfilePublisher>();
        services.AddScoped<IThemeProfilePublisher>(serviceProvider => serviceProvider.GetRequiredService<ThemeProfilePublisher>());
        services.AddScoped<IThemeProfileItemHandler, ThemeTemplateAndResourceHandler>();
        services.AddScoped<IThemeProfileItemHandler, ThemeWidgetHandler>();
        services.AddScoped<ThemeWidgets>();
        services.AddScoped<ThemeZones>();
        services.AddPermissionProvider<ThemeDesignerPermissionsProvider>();
        services.AddScoped<IThemeShapeExplorer, ThemeShapeExplorer>();
        services.AddScoped<IThemeFileTemplates, ThemeFileTemplates>();
        services.AddScoped<IThemePagePreviewer, ThemePagePreviewer>();

        services
            .AddOptions<ThemeProfileItemOptions>()
            .Configure<IStringLocalizer<Startup>>(AddSources);

        // Previews request the site's own pages; a redirect (to the login page, say) is reported, not followed.
        services.AddHttpClient(ThemePagePreviewer.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(30))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        services.AddScoped<ISiteResourcesHandler, ThemeProfileSiteResourcesHandler>();

        // Shape binding resolvers and display events run in the order they are registered, and the first resolver
        // that returns a binding wins. The profile's resolver goes before Orchard Core's template resolvers, and the
        // profile's cache events before Dynamic Cache's.
        InsertFirst<IShapeBindingResolver, ThemeProfileShapeBindingResolver>(services);
        InsertFirst<IShapeDisplayEvents, ThemeProfileCacheEvents>(services);
        services.AddScoped<IShapeDisplayEvents, ThemeShapeTraceEvents>();

        services.AddDisplayDriver<ThemeProfileSummary, ThemeProfileSummaryDisplayDriver>();
        services.AddDisplayDriver<ThemeProfileVersionSummary, ThemeProfileVersionSummaryDisplayDriver>();
        services.AddDisplayDriver<ThemeProfileItemRow, ThemeProfileItemRowDisplayDriver>();
        services.AddDisplayDriver<ThemeProfileItemVersionSummary, ThemeProfileItemVersionSummaryDisplayDriver>();
        services.AddDisplayDriver<ThemeFileTemplate, ThemeFileTemplateDisplayDriver>();
        services.AddDisplayDriver<ThemeProfileItem, ThemeTemplateItemDisplayDriver>();
        services.AddDisplayDriver<ThemeProfileItem, ThemeResourceItemDisplayDriver>();
        services.AddDisplayDriver<ThemeProfileItem, ThemeWidgetItemDisplayDriver>();
        services.AddDisplayDriver<ThemeProfileItemRow, ThemeWidgetRowDisplayDriver>();
        services.Configure<MvcOptions>(options =>
        {
            options.Filters.Add<ThemeProfilePreviewFilter>();
            options.Filters.Add<ThemeProfileWidgetFilter>();
        });
        services.AddNavigationProvider<ThemeDesignerAdminMenu>();
    }

    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        // The stylesheets and scripts of the published profile, and of the one a designer previews.
        routes.MapGet("/" + ThemeDesignerConstants.PublishedResourcesRoutePrefix + "/{fileName}", ProfileResourceEndpoints.GetPublishedAsync)
            .WithName("ThemeDesignerPublishedResource");
        routes.MapGet("/" + ThemeDesignerConstants.PreviewResourcesRoutePrefix + "/{fileName}", ProfileResourceEndpoints.GetPreviewAsync)
            .WithName("ThemeDesignerPreviewResource");
    }

    internal static void AddSources(ThemeProfileItemOptions options, IStringLocalizer S)
    {
        options.AddSource(ThemeProfileItemKinds.SiteTemplate, source =>
        {
            source.DisplayName = S["Front-end template"];
            source.PluralName = S["Front-end templates"];
            source.Description = S["Liquid that takes the place of what the theme renders on the site's pages, such as its layout, its menu or a type of content."];
            source.Icon = "fa-solid fa-palette";
            source.Order = 10;
            source.Permissions = [ThemeDesignerPermissions.ManageTemplates, LiquidPermissions.ManageLiquidTemplates];
        });
        options.AddSource(ThemeProfileItemKinds.AdminTemplate, source =>
        {
            source.DisplayName = S["Admin template"];
            source.PluralName = S["Admin templates"];
            source.Description = S["Liquid that takes the place of what the admin theme renders on the admin's pages."];
            source.Icon = "fa-solid fa-gauge";
            source.Order = 20;
            source.Permissions = [ThemeDesignerPermissions.ManageAdminTemplates, LiquidPermissions.ManageLiquidTemplates];
        });
        options.AddSource(ThemeProfileItemKinds.Stylesheet, source =>
        {
            source.DisplayName = S["Stylesheet"];
            source.PluralName = S["Stylesheets"];
            source.Description = S["CSS for every page, for one side of the site, or for the pages whose templates ask for it."];
            source.Icon = "fa-solid fa-paintbrush";
            source.Order = 30;
            source.Permissions = [SiteResourcesPermissions.ManageSiteResources];
        });
        options.AddSource(ThemeProfileItemKinds.Script, source =>
        {
            source.DisplayName = S["Script"];
            source.PluralName = S["Scripts"];
            source.Description = S["JavaScript for every page, for one side of the site, or for the pages whose templates ask for it."];
            source.Icon = "fa-solid fa-file-code";
            source.Order = 40;
            source.Permissions = [SiteResourcesPermissions.ManageSiteResources];
        });
        options.AddSource(ThemeProfileItemKinds.Widget, source =>
        {
            source.DisplayName = S["Widget"];
            source.PluralName = S["Widgets"];
            source.Description = S["A piece of content, such as a banner or a list of links, in a zone of the layout. It can show on every page, or only when its conditions are met."];
            source.Icon = "fa-solid fa-shapes";
            source.Order = 50;
            source.HasUniqueNames = false;
            source.Permissions = [ThemeDesignerPermissions.ManageWidgets];
        });
    }

    private static void InsertFirst<TService, TImplementation>(IServiceCollection services)
        where TService : class
        where TImplementation : class, TService
    {
        var descriptor = ServiceDescriptor.Scoped<TService, TImplementation>();
        var index = 0;

        for (var i = 0; i < services.Count; i++)
        {
            if (services[i].ServiceType == typeof(TService))
            {
                index = i;

                break;
            }
        }

        services.Insert(index, descriptor);
    }
}

/// <summary>
/// Lets the pages say that the widgets of the site's layers show with every profile.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Layers)]
public sealed class LayersStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<ThemeWidgetOptions>(options => options.HasLayers = true);
    }
}

[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class RecipesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<ThemeProfileImporter>();
        services.AddRecipeExecutionStep<AppearanceProfilesStep>();
    }
}

[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<AppearanceProfilesDeploymentSource, AppearanceProfilesDeploymentStep, AppearanceProfilesDeploymentStepDriver>();
    }
}

/// <summary>
/// Describes the recipe and deployment steps to CrestApps Recipes, so the recipe editor and the AI can validate them.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipeSchemasStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, AppearanceProfilesRecipeStepSchema>();
        services.AddDeploymentStepSchema<AppearanceProfilesDeploymentStepSchema>();
    }
}

/// <summary>
/// Keeps previews out of the cache the visitors' pages come from.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.DynamicCache)]
public sealed class DynamicCacheStartup : StartupBase
{
    // After Dynamic Cache has registered the service this one wraps.
    public override int Order => 100;

    public override void ConfigureServices(IServiceCollection services)
    {
        var inner = services.LastOrDefault(descriptor => descriptor.ServiceType == typeof(IDynamicCacheService));

        if (inner is null)
        {
            return;
        }

        services.Remove(inner);
        services.AddScoped<IDynamicCacheService>(serviceProvider => new ThemePreviewDynamicCacheService(
            (IDynamicCacheService)(inner.ImplementationInstance ??
                inner.ImplementationFactory?.Invoke(serviceProvider) ??
                ActivatorUtilities.CreateInstance(serviceProvider, inner.ImplementationType)),
            serviceProvider));
    }
}
