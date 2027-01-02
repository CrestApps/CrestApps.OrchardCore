using CrestApps.Core.Models;
using CrestApps.Core.Services;
using Json.Schema;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Expenses.Portability;

/// <summary>Exports every mileage rate.</summary>
public sealed class MileageRatesDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<MileageRatesDeploymentStep>("Expenses");
    private static readonly LocalizationSource _title = LocalizationSource.Create<MileageRatesDeploymentStep>("Mileage rates");

    /// <inheritdoc/>
    public static string Name => ExpensesConstants.RecipeSteps.MileageRates;

    /// <inheritdoc/>
    public static LocalizationSource Category => _category;

    /// <inheritdoc/>
    public static LocalizationSource Title => _title;
}
