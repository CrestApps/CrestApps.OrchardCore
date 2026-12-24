using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Deployments.Steps;

/// <summary>
/// Represents a deployment step that exports messaging templates.
/// </summary>
public sealed class OmnichannelMessageTemplateDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<OmnichannelMessageTemplateDeploymentStep>("Omnichannel");
    private static readonly LocalizationSource _title = LocalizationSource.Create<OmnichannelMessageTemplateDeploymentStep>("Messaging templates");

    /// <inheritdoc />
    public static string Name => MessagingDeploymentSteps.MessageTemplate;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}
