using CrestApps.OrchardCore.AccountingSync.Deployments;
using CrestApps.OrchardCore.AccountingSync.Recipes;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AccountingSync;

[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, AccountingMappingsRecipeStepSchema>();
        services.AddDeploymentStepSchema<AccountingMappingsDeploymentStepSchema>();
        services.AddScoped<ISiteSettingsSchemaDefinition, AccountingSyncSettingsSchema>();
    }
}
