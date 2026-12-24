using CrestApps.OrchardCore.AI.A2A.Deployments;
using CrestApps.OrchardCore.AI.A2A.Recipes.Schemas;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.A2A;

/// <summary>
/// Registers the JSON schema of the A2A connections recipe step.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipeSchemasStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, A2AConnectionRecipeStep>();
        services.AddRecordsDeploymentStepSchema(nameof(A2AConnectionDeploymentStep), "A2A connections", "Exports the A2A connections, without their credentials.");
    }
}

/// <summary>
/// Registers the JSON schema of the A2A host site settings.
/// </summary>
[Feature(A2AConstants.Feature.Host)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class HostRecipeSchemasStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<ISiteSettingsSchemaDefinition, A2AHostSettingsSchema>();
    }
}
