using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Deployments.Steps;

/// <summary>
/// Represents a deployment step that exports Omnichannel dispositions.
/// </summary>
public sealed class OmnichannelDispositionDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<OmnichannelDispositionDeploymentStep>("Omnichannel");
    private static readonly LocalizationSource _title = LocalizationSource.Create<OmnichannelDispositionDeploymentStep>("Omnichannel dispositions");

    /// <inheritdoc />
    public static string Name => OmnichannelDeploymentSteps.Disposition;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}
