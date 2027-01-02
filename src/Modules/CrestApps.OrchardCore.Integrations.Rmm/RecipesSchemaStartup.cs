using CrestApps.Core.Services;
using CrestApps.OrchardCore.Assets;
using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.Integrations.Rmm.Portability;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Integrations.Rmm;

/// <summary>
/// Describes the RMM recipe and deployment steps to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, RmmConnectionsRecipeStepSchema>();
        services.AddScoped<IRecipeStep, RmmAccountMappingsRecipeStepSchema>();
        services.AddDeploymentStepSchema<RmmConnectionsDeploymentStepSchema>();
        services.AddDeploymentStepSchema<RmmAccountMappingsDeploymentStepSchema>();
    }
}
