using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Projects.Models;
using OrchardCore.Deployment;

namespace CrestApps.OrchardCore.Projects.Templates;

/// <summary>
/// Writes every project template into a deployment plan's recipe.
/// </summary>
internal sealed class ProjectTemplatesDeploymentSource : CatalogDeploymentSource<ProjectTemplatesDeploymentStep, ProjectTemplate>
{
    public ProjectTemplatesDeploymentSource(ICatalogManager<ProjectTemplate> manager)
        : base(ProjectTemplatesRecipeStep.EntriesName, manager)
    {
    }
}
