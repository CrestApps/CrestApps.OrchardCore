using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.PointOfSale.Deployments;

/// <summary>
/// Exports every point-of-sale register, with its store location, address, currency and roles, as a <c>Registers</c> recipe step. Shifts and sales stay on the site.
/// </summary>
public sealed class RegistersDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<RegistersDeploymentStep>("Commerce");
    private static readonly LocalizationSource _title = LocalizationSource.Create<RegistersDeploymentStep>("Registers");

    /// <inheritdoc/>
    public static string Name => PosConstants.Recipes.Registers;

    /// <inheritdoc/>
    public static LocalizationSource Category => _category;

    /// <inheritdoc/>
    public static LocalizationSource Title => _title;
}
