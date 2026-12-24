using CrestApps.OrchardCore.Omnichannel.Messaging.Recipes;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Deployments.Steps;

/// <summary>
/// A deployment step that exports every messaging routing rule.
/// </summary>
public sealed class MessagingRoutingRulesDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<MessagingRoutingRulesDeploymentStep>("Omnichannel");
    private static readonly LocalizationSource _title = LocalizationSource.Create<MessagingRoutingRulesDeploymentStep>("Messaging routing rules");

    /// <inheritdoc/>
    public static string Name => MessagingRoutingRulesStep.StepKey;

    /// <inheritdoc/>
    public static LocalizationSource Category => _category;

    /// <inheritdoc/>
    public static LocalizationSource Title => _title;
}
