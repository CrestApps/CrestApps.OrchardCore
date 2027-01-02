using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Integrations.Rmm.Core.Services;
using CrestApps.OrchardCore.Integrations.Rmm.Models;

namespace CrestApps.OrchardCore.Integrations.Rmm.Portability;

/// <summary>
/// Creates or updates account mappings, matched by <c>ItemId</c>, else by connection and organization.
/// </summary>
internal sealed class RmmAccountMappingsRecipeStep : CatalogRecipeStep<RmmAccountMapping>
{
    private readonly RmmAccountMappingStore _store;

    public RmmAccountMappingsRecipeStep(ICatalogManager<RmmAccountMapping> manager, RmmAccountMappingStore store)
        : base(RmmConstants.RecipeSteps.AccountMappings, RmmRecipeEntries.Mappings, manager)
    {
        _store = store;
    }

    protected override async ValueTask<RmmAccountMapping> FindExistingAsync(string id, JsonObject data)
        => !string.IsNullOrEmpty(id) && await Manager.FindByIdAsync(id) is { } mapping
            ? mapping
            : await _store.FindAsync(RmmRecipeEntries.Text(data, nameof(RmmAccountMapping.ConnectionId)), RmmRecipeEntries.Text(data, nameof(RmmAccountMapping.ExternalOrganizationId)));
}
