using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.PointOfSale.Deployments;

/// <summary>
/// Exports every department registers ring amounts up in, with its number, tax category, key color and limits, as a
/// <c>PosDepartments</c> recipe step. Add it before the registers step, whose keys name departments.
/// </summary>
public sealed class PosDepartmentsDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<PosDepartmentsDeploymentStep>("Commerce");
    private static readonly LocalizationSource _title = LocalizationSource.Create<PosDepartmentsDeploymentStep>("Register departments");

    /// <inheritdoc/>
    public static string Name => PosConstants.Recipes.Departments;

    /// <inheritdoc/>
    public static LocalizationSource Category => _category;

    /// <inheritdoc/>
    public static LocalizationSource Title => _title;
}
