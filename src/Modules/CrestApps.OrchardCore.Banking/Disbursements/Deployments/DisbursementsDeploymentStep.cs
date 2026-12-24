using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Banking.Disbursements.Deployments;

/// <summary>
/// Exports disbursements, for a site that takes over the payments of this one; imported disbursements are history.
/// </summary>
public sealed class DisbursementsDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<DisbursementsDeploymentStep>("Finance");
    private static readonly LocalizationSource _title = LocalizationSource.Create<DisbursementsDeploymentStep>("Disbursements");

    /// <inheritdoc />
    public static string Name => DisbursementsConstants.RecipeStepName;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}
