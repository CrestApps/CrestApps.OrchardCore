using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Recipes;
using OrchardCore.Deployment;

namespace CrestApps.OrchardCore.Projects.Deployments;

/// <summary>
/// Writes every project type into a deployment plan's recipe.
/// </summary>
internal sealed class ProjectTypesDeploymentSource : CatalogDeploymentSource<ProjectTypesDeploymentStep, ProjectType>
{
    public ProjectTypesDeploymentSource(ICatalogManager<ProjectType> manager)
        : base(ProjectTypesRecipeStep.EntriesName, manager)
    {
    }
}
