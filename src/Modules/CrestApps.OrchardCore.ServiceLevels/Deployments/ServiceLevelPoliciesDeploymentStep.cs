using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.ServiceLevels.Deployments;

/// <summary>
/// Exports every service level policy.
/// </summary>
public sealed class ServiceLevelPoliciesDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<ServiceLevelPoliciesDeploymentStep>("Configuration");
    private static readonly LocalizationSource _title = LocalizationSource.Create<ServiceLevelPoliciesDeploymentStep>("Service level policies");

    /// <inheritdoc />
    public static string Name => ServiceLevelsConstants.RecipeStepName;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}
