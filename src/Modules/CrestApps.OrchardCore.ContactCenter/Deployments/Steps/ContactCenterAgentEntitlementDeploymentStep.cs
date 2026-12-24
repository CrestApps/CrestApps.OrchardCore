using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.ContactCenter.Deployments.Steps;

/// <summary>
/// Represents a deployment step that exports manager-owned agent entitlements.
/// </summary>
public sealed class ContactCenterAgentEntitlementDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<ContactCenterAgentEntitlementDeploymentStep>("Contact center");
    private static readonly LocalizationSource _title = LocalizationSource.Create<ContactCenterAgentEntitlementDeploymentStep>("Contact center agent entitlements");

    /// <inheritdoc />
    public static string Name => ContactCenterDeploymentSteps.AgentEntitlement;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}
