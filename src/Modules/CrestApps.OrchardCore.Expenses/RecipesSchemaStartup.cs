using CrestApps.Core.Services;
using CrestApps.OrchardCore.Expenses.Portability;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Deployment;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Expenses;

/// <summary>
/// Describes the Expenses recipe and deployment steps and settings to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, ExpenseCategoriesRecipeStepSchema>();
        services.AddScoped<IRecipeStep, ExpensePoliciesRecipeStepSchema>();
        services.AddScoped<IRecipeStep, MileageRatesRecipeStepSchema>();
        services.AddScoped<IRecipeStep, ExpenseReportsRecipeStepSchema>();
        services.AddDeploymentStepSchema<ExpenseCategoriesDeploymentStepSchema>();
        services.AddDeploymentStepSchema<ExpensePoliciesDeploymentStepSchema>();
        services.AddDeploymentStepSchema<MileageRatesDeploymentStepSchema>();
        services.AddDeploymentStepSchema<ExpenseReportsDeploymentStepSchema>();
        services.AddScoped<ISiteSettingsSchemaDefinition, ExpenseSettingsSchema>();
    }
}
