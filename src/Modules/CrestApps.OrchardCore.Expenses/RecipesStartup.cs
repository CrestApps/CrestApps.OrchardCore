using CrestApps.Core.Services;
using CrestApps.OrchardCore.Expenses.Portability;
using CrestApps.OrchardCore.Projects;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Recipes;

namespace CrestApps.OrchardCore.Expenses;

/// <summary>
/// Imports expense categories, policies, mileage rates and reports with recipe steps.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class RecipesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<ExpenseCategoriesRecipeStep>();
        services.AddRecipeExecutionStep<ExpensePoliciesRecipeStep>();
        services.AddRecipeExecutionStep<MileageRatesRecipeStep>();
        services.AddRecipeExecutionStep<ExpenseReportsRecipeStep>();
    }
}
