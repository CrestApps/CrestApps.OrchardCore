using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Recipes;
using OrchardCore.Deployment;

namespace CrestApps.OrchardCore.ResourcePlanning.Deployments;

/// <summary>
/// Writes every capacity profile into a deployment plan's recipe.
/// </summary>
internal sealed class CapacityProfilesDeploymentSource : CatalogDeploymentSource<CapacityProfilesDeploymentStep, CapacityProfile>
{
    public CapacityProfilesDeploymentSource(ICatalogManager<CapacityProfile> manager)
        : base(CapacityProfilesRecipeStep.EntriesName, manager)
    {
    }

    protected override IEnumerable<CapacityProfile> Order(IEnumerable<CapacityProfile> entries)
        => entries.OrderBy(profile => profile.StaffMemberId, StringComparer.Ordinal);
}
