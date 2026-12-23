using System.Text.Json.Nodes;
using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Recipes;
using OrchardCore.Deployment;

namespace CrestApps.OrchardCore.TenantHierarchy.Deployments;

/// <summary>
/// Writes the records child tenants belong to into a <c>TenantHierarchyChildOwners</c> recipe step. A child tenant
/// without an owner is left out.
/// </summary>
internal sealed class ChildOwnersDeploymentSource : DeploymentSourceBase<ChildOwnersDeploymentStep>
{
    private readonly ChildTenantEntryStore _entryStore;

    public ChildOwnersDeploymentSource(ChildTenantEntryStore entryStore)
    {
        _entryStore = entryStore;
    }

    protected override async Task ProcessAsync(ChildOwnersDeploymentStep step, DeploymentPlanResult result)
    {
        var owners = new JsonArray();

        foreach (var entry in (await _entryStore.ListAsync()).Where(entry => !entry.Owner.IsEmpty).OrderBy(entry => entry.Slug, StringComparer.OrdinalIgnoreCase))
        {
            owners.Add(ChildOwnersStep.Export(entry));
        }

        result.Steps.Add(new JsonObject
        {
            ["name"] = TenantHierarchyConstants.Recipes.ChildOwners,
            [ChildOwnersStep.EntriesName] = owners,
        });
    }
}
