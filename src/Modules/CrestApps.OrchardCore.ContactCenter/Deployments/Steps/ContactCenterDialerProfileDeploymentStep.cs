using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.ContactCenter.Deployments.Steps;

/// <summary>
/// Represents a deployment step that exports Contact Center dialer profiles.
/// </summary>
public sealed class ContactCenterDialerProfileDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<ContactCenterDialerProfileDeploymentStep>("Contact center");
    private static readonly LocalizationSource _title = LocalizationSource.Create<ContactCenterDialerProfileDeploymentStep>("Contact center dialer profiles");

    /// <inheritdoc />
    public static string Name => ContactCenterDeploymentSteps.DialerProfile;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}
