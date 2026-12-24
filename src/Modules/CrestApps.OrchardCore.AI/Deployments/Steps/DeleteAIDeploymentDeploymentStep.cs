using CrestApps.OrchardCore.AI.Recipes;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.AI.Deployments.Steps;

/// <summary>
/// Represents a deployment step that exports AI deployment deletion instructions.
/// </summary>
public sealed class DeleteAIDeploymentDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<DeleteAIDeploymentDeploymentStep>("Artificial intelligence");
    private static readonly LocalizationSource _title = LocalizationSource.Create<DeleteAIDeploymentDeploymentStep>("Delete AI deployments");

    /// <inheritdoc />
    public static string Name => DeleteAIDeploymentStep.StepKey;

    /// <inheritdoc />
    public static LocalizationSource Category => _category;

    /// <inheritdoc />
    public static LocalizationSource Title => _title;

    /// <summary>
    /// Gets or sets the include all.
    /// </summary>
    public bool IncludeAll { get; set; }

    /// <summary>
    /// Gets or sets the deployment names.
    /// </summary>
    public string[] DeploymentNames { get; set; }
}
