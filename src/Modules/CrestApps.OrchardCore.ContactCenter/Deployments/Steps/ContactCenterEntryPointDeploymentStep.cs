using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.ContactCenter.Deployments.Steps;

/// <summary>
/// Represents a deployment step that exports Contact Center entry points.
/// </summary>
public sealed class ContactCenterEntryPointDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<ContactCenterEntryPointDeploymentStep>("Contact center");
    private static readonly LocalizationSource _title = LocalizationSource.Create<ContactCenterEntryPointDeploymentStep>("Contact center entry points");

    /// <inheritdoc />
    public static string Name => ContactCenterDeploymentSteps.EntryPoint;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}
