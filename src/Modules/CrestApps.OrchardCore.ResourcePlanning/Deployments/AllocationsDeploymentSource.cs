using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Recipes;
using OrchardCore.Deployment;

namespace CrestApps.OrchardCore.ResourcePlanning.Deployments;

/// <summary>
/// Writes every allocation into a deployment plan's recipe, by person and first date.
/// </summary>
internal sealed class AllocationsDeploymentSource : CatalogDeploymentSource<AllocationsDeploymentStep, Allocation>
{
    public AllocationsDeploymentSource(ICatalogManager<Allocation> manager)
        : base(AllocationsRecipeStep.EntriesName, manager)
    {
    }

    protected override IEnumerable<Allocation> Order(IEnumerable<Allocation> entries)
        => entries.OrderBy(allocation => allocation.StaffMemberId, StringComparer.Ordinal).ThenBy(allocation => allocation.StartDate);
}
