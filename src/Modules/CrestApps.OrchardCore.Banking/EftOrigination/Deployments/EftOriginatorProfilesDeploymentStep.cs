using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Banking.EftOrigination.Deployments;

/// <summary>
/// Exports the EFT originators.
/// </summary>
public sealed class EftOriginatorProfilesDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<EftOriginatorProfilesDeploymentStep>("Finance");
    private static readonly LocalizationSource _title = LocalizationSource.Create<EftOriginatorProfilesDeploymentStep>("EFT originators");

    /// <inheritdoc />
    public static string Name => EftOriginationConstants.ProfilesRecipeStepName;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}
