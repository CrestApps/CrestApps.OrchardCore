using CrestApps.OrchardCore.Banking.BankDebits.Deployments;
using CrestApps.OrchardCore.Banking.BankDebits.Recipes;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Banking.BankDebits;

/// <summary>
/// Describes the recipe and deployment steps to CrestApps Recipes.
/// </summary>
[Feature(BankDebitsConstants.Features.BankDebits)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, BankDebitSettingsRecipeStepSchema>();
        services.AddDeploymentStepSchema<BankDebitSettingsDeploymentStepSchema>();
    }
}
