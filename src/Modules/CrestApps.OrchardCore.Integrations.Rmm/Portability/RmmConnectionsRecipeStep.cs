using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Integrations.Rmm.Models;

namespace CrestApps.OrchardCore.Integrations.Rmm.Portability;

/// <summary>
/// Creates or updates RMM connections, matched by <c>ItemId</c>, else by <c>Name</c>. Credentials are not in the step:
/// they stay in the data connection the entry names.
/// </summary>
internal sealed class RmmConnectionsRecipeStep : CatalogRecipeStep<RmmConnection>
{
    public RmmConnectionsRecipeStep(ICatalogManager<RmmConnection> manager)
        : base(RmmConstants.RecipeSteps.Connections, RmmRecipeEntries.Connections, manager)
    {
    }

    protected override async ValueTask<RmmConnection> FindExistingAsync(string id, JsonObject data)
    {
        if (!string.IsNullOrEmpty(id) && await Manager.FindByIdAsync(id) is { } connection)
        {
            return connection;
        }

        var name = RmmRecipeEntries.Text(data, nameof(RmmConnection.Name));

        return string.IsNullOrEmpty(name)
            ? null
            : (await Manager.GetAllAsync()).FirstOrDefault(candidate => string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase));
    }
}
