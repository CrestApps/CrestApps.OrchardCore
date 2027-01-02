using CrestApps.Core.Services;
using CrestApps.OrchardCore.AccountingSync.Recipes;
using CrestApps.OrchardCore.DataConnectors;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Recipes;

namespace CrestApps.OrchardCore.AccountingSync;

[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class RecipesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<AccountingMappingsRecipeStep>();
    }
}
