using CrestApps.Core.Services;
using Json.Schema;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Projects.Deployments;

/// <summary>
/// Exports every project task and milestone.
/// </summary>
public sealed class ProjectTasksDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<ProjectTasksDeploymentStep>("Projects");
    private static readonly LocalizationSource _title = LocalizationSource.Create<ProjectTasksDeploymentStep>("Project tasks");

    /// <inheritdoc/>
    public static string Name => ProjectsConstants.RecipeSteps.ProjectTasks;

    /// <inheritdoc/>
    public static LocalizationSource Category => _category;

    /// <inheritdoc/>
    public static LocalizationSource Title => _title;
}
