using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Deployments;

/// <summary>
/// Exports the ACH originators. Files and returns are records of what happened and stay on the site.
/// </summary>
public sealed class AchOriginatorProfilesDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<AchOriginatorProfilesDeploymentStep>("Finance");
    private static readonly LocalizationSource _title = LocalizationSource.Create<AchOriginatorProfilesDeploymentStep>("ACH originators");

    /// <inheritdoc />
    public static string Name => AchOriginationConstants.ProfilesRecipeStepName;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}
