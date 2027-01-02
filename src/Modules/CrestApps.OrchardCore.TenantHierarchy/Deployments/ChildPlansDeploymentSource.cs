using System.Text.Json.Nodes;
using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Recipes;
using OrchardCore.Deployment;

namespace CrestApps.OrchardCore.TenantHierarchy.Deployments;

/// <summary>
/// Writes the plans of child tenants into a <c>TenantHierarchyChildPlans</c> recipe step. A child tenant without a plan, or
/// with one that a module keeps up to date, is left out.
/// </summary>
internal sealed class ChildPlansDeploymentSource : DeploymentSourceBase<ChildPlansDeploymentStep>
{
    private readonly ChildTenantEntryStore _entryStore;

    public ChildPlansDeploymentSource(ChildTenantEntryStore entryStore)
    {
        _entryStore = entryStore;
    }

    protected override async Task ProcessAsync(ChildPlansDeploymentStep step, DeploymentPlanResult result)
    {
        var plans = new JsonArray();

        foreach (var entry in (await _entryStore.ListAsync()).Where(entry => entry.Plan is { ManagedBy: null or "" }).OrderBy(entry => entry.Slug, StringComparer.OrdinalIgnoreCase))
        {
            plans.Add(ChildPlansStep.Export(entry));
        }

        result.Steps.Add(new JsonObject
        {
            ["name"] = TenantHierarchyConstants.Recipes.ChildPlans,
            [ChildPlansStep.EntriesName] = plans,
        });
    }
}
