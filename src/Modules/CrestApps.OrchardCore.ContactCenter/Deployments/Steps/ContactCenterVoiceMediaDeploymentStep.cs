using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.ContactCenter.Deployments.Steps;

/// <summary>
/// Represents a deployment step that exports voice media clips.
/// </summary>
public sealed class ContactCenterVoiceMediaDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<ContactCenterVoiceMediaDeploymentStep>("Contact center");
    private static readonly LocalizationSource _title = LocalizationSource.Create<ContactCenterVoiceMediaDeploymentStep>("Contact center voice media library");

    /// <inheritdoc />
    public static string Name => ContactCenterDeploymentSteps.VoiceMedia;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}
