using CrestApps.Core.Services;
using CrestApps.OrchardCore.Inventory.Core;
using Json.Schema;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Inventory.Tracking;

/// <summary>
/// Exports the stock held for demands.
/// </summary>
public sealed class StockHoldsDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<StockHoldsDeploymentStep>("Inventory");
    private static readonly LocalizationSource _title = LocalizationSource.Create<StockHoldsDeploymentStep>("Stock holds");

    /// <inheritdoc/>
    public static string Name => InventoryConstants.StockHoldsRecipeStep;

    /// <inheritdoc/>
    public static LocalizationSource Category => _category;

    /// <inheritdoc/>
    public static LocalizationSource Title => _title;
}
