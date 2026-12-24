using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Theming.Core;
using CrestApps.OrchardCore.Theming.Deployments;
using CrestApps.OrchardCore.Theming.Drivers;
using CrestApps.OrchardCore.Theming.Endpoints;
using CrestApps.OrchardCore.Theming.Handlers;
using CrestApps.OrchardCore.Theming.Migrations;
using CrestApps.OrchardCore.Theming.Models;
using CrestApps.OrchardCore.Theming.Navigation;
using CrestApps.OrchardCore.Theming.Recipes;
using CrestApps.OrchardCore.Theming.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes;
using OrchardCore.ResourceManagement;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;
using OrchardCore.Settings.Deployment;
using OrchardCore.Themes.Models;

namespace CrestApps.OrchardCore.Theming;

/// <summary>
/// Registers the color schemes, their screens, the scheme picker and the logo settings.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddThemingCore();
        services.AddCatalogManagers();
        services.AddScoped<ICatalogEntryHandler<ThemeScheme>, ThemeSchemeHandler>();
        services.AddScoped<ThemeLogoStore>();

        services.AddDisplayDriver<ThemeScheme, ThemeSchemeDisplayDriver>();
        services.AddDisplayDriver<ThemeEntry, ThemeEntryThemingDisplayDriver>();
        services.AddSiteDisplayDriver<ThemeBrandingSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(ThemingConstants.SettingsGroupId, ThemingPermissions.ManageSiteTheme);

        services.AddPermissionProvider<ThemingPermissionProvider>();
        services.AddBreadcrumbProvider<ThemesBreadcrumbProvider>();
        services.AddResourceConfiguration<ResourceManagementOptionsConfiguration>();

        services.AddRecipeExecutionStep<ThemeSchemesStep>();
        services.AddDataMigration<ThemeSchemeMigrations>();
    }

    /// <inheritdoc/>
    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
        => routes.MapThemeSchemeStylesheet();
}

/// <summary>
/// Color schemes and the logo settings travel with deployment plans.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class DeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<ThemeSchemesDeploymentSource, ThemeSchemesDeploymentStep, SummaryDeploymentStepDisplayDriver<ThemeSchemesDeploymentStep>>();
        services.AddSiteSettingsPropertyDeploymentStep<ThemeBrandingSettings, DeploymentStartup>(
            S => S["Site theme settings"],
            S => S["Whether the site's header shows the logo and the site name, and where the logo is in the media library. The picture itself isn't exported."]);
    }
}

/// <summary>
/// Describes the schemes recipe step and the logo settings to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipeSchemasStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, ThemeSchemesRecipeStepSchema>();
        services.AddScoped<ISiteSettingsSchemaDefinition, ThemeBrandingSettingsSchema>();
        services.AddRecordsDeploymentStepSchema(nameof(ThemeSchemesDeploymentStep), "Color schemes of the site theme", "Exports the color schemes visitors can pick from, and which one is the default.");
    }
}
