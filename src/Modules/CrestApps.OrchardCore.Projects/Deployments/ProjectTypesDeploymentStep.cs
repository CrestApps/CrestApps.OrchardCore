using CrestApps.Core.Services;
using Json.Schema;
using OrchardCore.Deployment;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Projects.Deployments;

/// <summary>
/// Exports every project type.
/// </summary>
public sealed class ProjectTypesDeploymentStep : DeploymentStep, IDeploymentStepDescriptor
{
    private static readonly LocalizationSource _category = LocalizationSource.Create<ProjectTypesDeploymentStep>("Projects");
    private static readonly LocalizationSource _title = LocalizationSource.Create<ProjectTypesDeploymentStep>("Project types");

    /// <inheritdoc/>
    public static string Name => ProjectsConstants.RecipeSteps.ProjectTypes;

    /// <inheritdoc/>
    public static LocalizationSource Category => _category;

    /// <inheritdoc/>
    public static LocalizationSource Title => _title;
}
