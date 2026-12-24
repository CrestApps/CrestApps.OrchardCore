using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Telephony.Deployments.Steps;

/// <summary>
/// Represents a deployment step that exports telephony extensions.
/// </summary>
public sealed class TelephonyExtensionDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<TelephonyExtensionDeploymentStep>("Telephony");
    private static readonly LocalizationSource _title = LocalizationSource.Create<TelephonyExtensionDeploymentStep>("Telephony extensions");

    /// <inheritdoc />
    public static string Name => TelephonyDeploymentSteps.Extension;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}
