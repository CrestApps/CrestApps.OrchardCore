using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Deployments.Steps;

/// <summary>
/// Represents a deployment step that exports the lead statuses.
/// </summary>
public sealed class LeadStatusDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<LeadStatusDeploymentStep>("Omnichannel");
    private static readonly LocalizationSource _title = LocalizationSource.Create<LeadStatusDeploymentStep>("Omnichannel lead statuses");

    /// <inheritdoc />
    public static string Name => OmnichannelDeploymentSteps.LeadStatus;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}
