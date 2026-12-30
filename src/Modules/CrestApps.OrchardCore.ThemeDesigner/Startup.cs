using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.SiteResources;
using CrestApps.OrchardCore.SiteResources.Services;
using CrestApps.OrchardCore.ThemeDesigner.Deployments;
using CrestApps.OrchardCore.ThemeDesigner.Drivers;
using CrestApps.OrchardCore.ThemeDesigner.Endpoints;
using CrestApps.OrchardCore.ThemeDesigner.Filters;
using CrestApps.OrchardCore.ThemeDesigner.Indexes;
using CrestApps.OrchardCore.ThemeDesigner.Liquid;
using CrestApps.OrchardCore.ThemeDesigner.Migrations;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Navigation;
using CrestApps.OrchardCore.ThemeDesigner.Recipes;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using CrestApps.OrchardCore.ThemeDesigner.StarterDesigns;
using CrestApps.OrchardCore.ThemeDesigner.Storage;
using CrestApps.OrchardCore.ThemeDesigner.ViewModels;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.TagHelpers;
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
using OrchardCore.Liquid;
using OrchardCore.Lists.Services;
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
        services.AddScoped<ThemeShapeTrace>();
        services.AddScoped<ThemePrivateRendering>();
        services.AddScoped<ITagHelperInitializer<CacheTagHelper>, ThemeCacheTagHelperInitializer<CacheTagHelper>>();
        services.AddScoped<ITagHelperInitializer<DistributedCacheTagHelper>, ThemeCacheTagHelperInitializer<DistributedCacheTagHelper>>();
        services.AddScoped<IShapeDisplayEvents, ThemeShapeTraceEvents>();

        services.AddDisplayDriver<ThemeProfileSummary, ThemeProfileSummaryDisplayDriver>();
        services.AddDisplayDriver<ThemeProfileVersionSummary, ThemeProfileVersionSummaryDisplayDriver>();
        services.AddDisplayDriver<ThemeProfileVersionItem, ThemeProfileVersionItemDisplayDriver>();
        services.AddDisplayDriver<ThemeProfileItemRow, ThemeProfileItemRowDisplayDriver>();
        services.AddDisplayDriver<ThemeProfileItemVersionSummary, ThemeProfileItemVersionSummaryDisplayDriver>();
        services.AddDisplayDriver<ThemeFileTemplate, ThemeFileTemplateDisplayDriver>();
        services.AddDisplayDriver<ThemeProfileItem, ThemeTemplateItemDisplayDriver>();
        services.AddDisplayDriver<ThemeProfileItem, ThemeResourceItemDisplayDriver>();
        services.Configure<MvcOptions>(options =>
        {
            options.Filters.Add<ThemePrivateRenderingFilter>();
            options.Filters.Add<ThemeProfilePreviewFilter>();
        });
        services.AddNavigationProvider<ThemeDesignerAdminMenu>();

        services.Configure<ThemeStarterDesignOptions>(options => options.AddFolder(ThemeDesignerConstants.Features.ThemeDesigner));
        services.AddSingleton<IThemeStarterDesignProvider, StarterDesignFolderProvider>();
        services.AddScoped<IThemeStarterDesignManager, ThemeStarterDesignManager>();
        services.AddDisplayDriver<ThemeStarterDesignViewModel, ThemeStarterDesignDisplayDriver>();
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
/// Lets the templates of a starter design show the site's content, whatever its types are called.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Contents)]
public sealed class ContentsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<ThemeWaitingListItems>();
        services.AddScoped<ContentCardReader>();
        services.AddScoped<IStarterDesignSectionSource, StarterDesignSectionSource>();
        services.AddLiquidFilter<ContentCardFilter>("content_card");
        services.AddLiquidFilter<ContentCardsFilter>("content_cards");
    }
}

/// <summary>
/// Shows previews with the changes that wait in the draft of a menu.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Menu)]
public sealed class MenuStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddShapeTableProvider<ThemeWaitingMenuShapes>();
}

/// <summary>
/// Shows previews with the draft items of a list.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Lists)]
public sealed class ListsStartup : StartupBase
{
    // After Lists has registered the service and the filter this one takes the place of.
    public override int Order => 100;

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddLiquidFilter<ThemeListItemsFilter>("list_items");
        services.AddLiquidFilter<ThemeListCountFilter>("list_count");

        var inner = services.LastOrDefault(descriptor => descriptor.ServiceType == typeof(IContainerService));

        if (inner is null)
        {
            return;
        }

        services.Remove(inner);
        services.AddScoped<IContainerService>(serviceProvider => new ThemeContainerService(
            (IContainerService)(inner.ImplementationInstance ??
                inner.ImplementationFactory?.Invoke(serviceProvider) ??
                ActivatorUtilities.CreateInstance(serviceProvider, inner.ImplementationType)),
            serviceProvider.GetRequiredService<ThemeWaitingListItems>()));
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
