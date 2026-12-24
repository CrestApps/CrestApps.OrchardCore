using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Deployments.Steps;

/// <summary>
/// Represents a deployment step that exports Omnichannel re-engagement cadences.
/// </summary>
public sealed class CadenceDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<CadenceDeploymentStep>("Omnichannel");
    private static readonly LocalizationSource _title = LocalizationSource.Create<CadenceDeploymentStep>("Omnichannel cadences");

    /// <inheritdoc />
    public static string Name => OmnichannelDeploymentSteps.Cadence;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}
