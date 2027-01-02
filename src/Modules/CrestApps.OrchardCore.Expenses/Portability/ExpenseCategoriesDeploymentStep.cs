using CrestApps.Core.Models;
using CrestApps.Core.Services;
using Json.Schema;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Expenses.Portability;

/// <summary>Exports every expense category.</summary>
public sealed class ExpenseCategoriesDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<ExpenseCategoriesDeploymentStep>("Expenses");
    private static readonly LocalizationSource _title = LocalizationSource.Create<ExpenseCategoriesDeploymentStep>("Expense categories");

    /// <inheritdoc/>
    public static string Name => ExpensesConstants.RecipeSteps.Categories;

    /// <inheritdoc/>
    public static LocalizationSource Category => _category;

    /// <inheritdoc/>
    public static LocalizationSource Title => _title;
}
