using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.AgenticCommerce.Deployments;

/// <summary>
/// Exports the AI agent platforms, without their credentials.
/// </summary>
public sealed class AgentPlatformsDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    /// <summary>
    /// The step's name.
    /// </summary>
    public const string StepName = "AgentPlatforms";

    private static readonly LocalizationSource _category = LocalizationSource.Create<AgentPlatformsDeploymentStep>("Commerce");
    private static readonly LocalizationSource _title = LocalizationSource.Create<AgentPlatformsDeploymentStep>("AI agent platforms");

    /// <inheritdoc />
    public static string Name => StepName;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;
}
