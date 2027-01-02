using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Recipes;
using OrchardCore.Deployment;

namespace CrestApps.OrchardCore.Projects.Deployments;

/// <summary>
/// Writes every project into a deployment plan's recipe.
/// </summary>
internal sealed class ProjectsDeploymentSource : CatalogDeploymentSource<ProjectsDeploymentStep, Project>
{
    public ProjectsDeploymentSource(ICatalogManager<Project> manager)
        : base(ProjectsRecipeStep.EntriesName, manager)
    {
    }
}
