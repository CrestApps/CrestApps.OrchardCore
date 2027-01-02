using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Consent.Deployments;

/// <summary>
/// Exports the consents people gave.
/// </summary>
public sealed class ConsentGrantsDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<ConsentGrantsDeploymentStep>("Communication");
    private static readonly LocalizationSource _title = LocalizationSource.Create<ConsentGrantsDeploymentStep>("Consents");

    /// <summary>
    /// Gets the name of the step.
    /// </summary>
    public static string Name => nameof(ConsentGrantsDeploymentStep);

    /// <summary>
    /// Gets the category of the step.
    /// </summary>
    public static LocalizationSource Category => _category;

    /// <summary>
    /// Gets the title of the step.
    /// </summary>
    public static LocalizationSource Title => _title;
}
