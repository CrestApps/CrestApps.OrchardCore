using CrestApps.Core.Services;
using CrestApps.OrchardCore.Inventory.Core;
using Json.Schema;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Inventory.Tracking;

/// <summary>
/// Exports every serial number and lot.
/// </summary>
public sealed class TrackedUnitsDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<TrackedUnitsDeploymentStep>("Inventory");
    private static readonly LocalizationSource _title = LocalizationSource.Create<TrackedUnitsDeploymentStep>("Serial numbers and lots");

    /// <inheritdoc/>
    public static string Name => InventoryConstants.TrackedUnitsRecipeStep;

    /// <inheritdoc/>
    public static LocalizationSource Category => _category;

    /// <inheritdoc/>
    public static LocalizationSource Title => _title;
}
