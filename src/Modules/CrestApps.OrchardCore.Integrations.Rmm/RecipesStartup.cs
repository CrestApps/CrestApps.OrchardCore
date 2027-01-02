using CrestApps.Core.Services;
using CrestApps.OrchardCore.Assets;
using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.Integrations.Rmm.Portability;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Recipes;

namespace CrestApps.OrchardCore.Integrations.Rmm;

/// <summary>
/// Imports RMM connections and account mappings with recipe steps.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class RecipesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<RmmConnectionsRecipeStep>();
        services.AddRecipeExecutionStep<RmmAccountMappingsRecipeStep>();
    }
}
