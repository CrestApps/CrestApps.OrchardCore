using CrestApps.OrchardCore.Inventory.Recipes;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Recipes;

namespace CrestApps.OrchardCore.Inventory;

[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class RecipesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<StockStep>();
        services.AddRecipeExecutionStep<StockLocationsStep>();
        services.AddScoped<IRecipeStep, StockLocationsRecipeStepSchema>();
    }
}
