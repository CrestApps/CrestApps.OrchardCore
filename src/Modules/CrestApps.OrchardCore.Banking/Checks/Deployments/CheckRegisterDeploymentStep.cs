using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Banking.Checks.Deployments;

/// <summary>
/// Exports the check register, for a site that takes over the checks of this one; imported checks are history.
/// </summary>
public sealed class CheckRegisterDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<CheckRegisterDeploymentStep>("Finance");
    private static readonly LocalizationSource _title = LocalizationSource.Create<CheckRegisterDeploymentStep>("Check register");

    /// <inheritdoc />
    public static string Name => ChecksConstants.RegisterRecipeStepName;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}
