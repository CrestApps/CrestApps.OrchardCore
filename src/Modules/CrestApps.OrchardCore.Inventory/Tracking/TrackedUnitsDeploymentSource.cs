using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using OrchardCore.Deployment;

namespace CrestApps.OrchardCore.Inventory.Tracking;

/// <summary>
/// Writes every serial number and lot into a deployment plan's recipe.
/// </summary>
internal sealed class TrackedUnitsDeploymentSource : CatalogDeploymentSource<TrackedUnitsDeploymentStep, TrackedUnit>
{
    public TrackedUnitsDeploymentSource(ICatalogManager<TrackedUnit> manager)
        : base(TrackedUnitsRecipeStep.EntriesName, manager)
    {
    }
}
