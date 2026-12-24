using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Deployments.Steps;

/// <summary>
/// Represents a deployment step that exports the actions a subject disposition triggers.
/// </summary>
public sealed class OmnichannelSubjectActionDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<OmnichannelSubjectActionDeploymentStep>("Omnichannel");
    private static readonly LocalizationSource _title = LocalizationSource.Create<OmnichannelSubjectActionDeploymentStep>("Omnichannel subject actions");

    /// <inheritdoc />
    public static string Name => OmnichannelDeploymentSteps.SubjectAction;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}
