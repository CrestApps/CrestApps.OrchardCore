using CrestApps.Core.Services;
using Json.Schema;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Projects.Deployments;

/// <summary>
/// Exports every project, with its phases, team, budget lines and baselines.
/// </summary>
public sealed class ProjectsDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<ProjectsDeploymentStep>("Projects");
    private static readonly LocalizationSource _title = LocalizationSource.Create<ProjectsDeploymentStep>("Projects");

    /// <inheritdoc/>
    public static string Name => ProjectsConstants.RecipeSteps.Projects;

    /// <inheritdoc/>
    public static LocalizationSource Category => _category;

    /// <inheritdoc/>
    public static LocalizationSource Title => _title;
}
