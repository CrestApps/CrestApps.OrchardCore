using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Recipes;
using OrchardCore.Deployment;

namespace CrestApps.OrchardCore.Projects.Deployments;

/// <summary>
/// Writes every project task into a deployment plan's recipe, in project and task order, so predecessors come first.
/// </summary>
internal sealed class ProjectTasksDeploymentSource : CatalogDeploymentSource<ProjectTasksDeploymentStep, ProjectTask>
{
    public ProjectTasksDeploymentSource(ICatalogManager<ProjectTask> manager)
        : base(ProjectTasksRecipeStep.EntriesName, manager)
    {
    }

    protected override IEnumerable<ProjectTask> Order(IEnumerable<ProjectTask> entries)
        => entries.OrderBy(task => task.ProjectId, StringComparer.Ordinal).ThenBy(task => task.Order);
}
