using CrestApps.OrchardCore.AI.Recipes;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.AI.Deployments.Steps;

/// <summary>
/// Represents a deployment step that exports AI profiles.
/// </summary>
public sealed class AIProfileDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<AIProfileDeploymentStep>("Artificial intelligence");
    private static readonly LocalizationSource _title = LocalizationSource.Create<AIProfileDeploymentStep>("AI profiles");

    /// <inheritdoc />
    public static string Name => AIProfileStep.StepKey;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;

    /// <summary>
    /// Gets or sets the include all.
    /// </summary>
    public bool IncludeAll { get; set; }

    /// <summary>
    /// Gets or sets the profile names.
    /// </summary>
    public string[] ProfileNames { get; set; }
}
