using CrestApps.Core.Models;
using CrestApps.Core.Services;
using Json.Schema;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Expenses.Portability;

/// <summary>Exports every expense policy.</summary>
public sealed class ExpensePoliciesDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<ExpensePoliciesDeploymentStep>("Expenses");
    private static readonly LocalizationSource _title = LocalizationSource.Create<ExpensePoliciesDeploymentStep>("Expense policies");

    /// <inheritdoc/>
    public static string Name => ExpensesConstants.RecipeSteps.Policies;

    /// <inheritdoc/>
    public static LocalizationSource Category => _category;

    /// <inheritdoc/>
    public static LocalizationSource Title => _title;
}
