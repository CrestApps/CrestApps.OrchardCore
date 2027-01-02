using CrestApps.Core.Services;
using CrestApps.OrchardCore.AccountingSync.Deployments;
using CrestApps.OrchardCore.AccountingSync.Recipes;
using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;
using OrchardCore.Settings;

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
