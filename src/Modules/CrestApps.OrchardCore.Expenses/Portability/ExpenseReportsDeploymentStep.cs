using CrestApps.Core.Models;
using CrestApps.Core.Services;
using Json.Schema;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Expenses.Portability;

/// <summary>Exports every expense report with its items.</summary>
public sealed class ExpenseReportsDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<ExpenseReportsDeploymentStep>("Expenses");
    private static readonly LocalizationSource _title = LocalizationSource.Create<ExpenseReportsDeploymentStep>("Expense reports");

    /// <inheritdoc/>
    public static string Name => ExpensesConstants.RecipeSteps.Reports;

    /// <inheritdoc/>
    public static LocalizationSource Category => _category;

    /// <inheritdoc/>
    public static LocalizationSource Title => _title;
}
