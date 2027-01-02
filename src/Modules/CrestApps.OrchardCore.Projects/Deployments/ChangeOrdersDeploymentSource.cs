using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Recipes;
using OrchardCore.Deployment;

namespace CrestApps.OrchardCore.Projects.Deployments;

/// <summary>
/// Writes every change order into a deployment plan's recipe.
/// </summary>
internal sealed class ChangeOrdersDeploymentSource : CatalogDeploymentSource<ChangeOrdersDeploymentStep, ChangeOrder>
{
    public ChangeOrdersDeploymentSource(ICatalogManager<ChangeOrder> manager)
        : base(ChangeOrdersRecipeStep.EntriesName, manager)
    {
    }
}
