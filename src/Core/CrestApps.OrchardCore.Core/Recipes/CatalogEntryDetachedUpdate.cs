using System.Text.Json.Nodes;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.Core.Recipes;

/// <summary>
/// Applies JSON onto a detached copy of a catalog entry the way the entry's manager applies it on update, so the update
/// can be checked before anything is written.
/// </summary>
public static class CatalogEntryDetachedUpdate
{
    /// <summary>
    /// Applies the JSON onto the copy through the entry's own handlers
    /// (<see cref="ICatalogEntryHandler{T}.UpdatingAsync"/>), exactly as the update will, so a handler that resolves values
    /// while it applies the JSON is checked on what will really be saved. When the shell has no handlers, the JSON is
    /// applied with <see cref="CatalogDeploymentSerializer.Populate"/> unless <paramref name="populate"/> says otherwise.
    /// </summary>
    /// <typeparam name="TEntry">The catalog entry type.</typeparam>
    /// <param name="candidate">The detached copy, changed in place.</param>
    /// <param name="data">The JSON of the update.</param>
    /// <param name="populate">Applies the JSON when the shell has no handlers, or <see langword="null"/> for the default.</param>
    /// <returns>A task that completes when the JSON is applied.</returns>
    public static async ValueTask ApplyAsync<TEntry>(TEntry candidate, JsonObject data, Action<TEntry, JsonObject> populate = null)
        where TEntry : CatalogItem
    {
        ArgumentNullException.ThrowIfNull(candidate);

        var handlers = ShellScope.Services?.GetServices<ICatalogEntryHandler<TEntry>>()?.ToArray() ?? [];

        if (handlers.Length == 0)
        {
            if (populate is null)
            {
                CatalogDeploymentSerializer.Populate(candidate, data);
            }
            else
            {
                populate(candidate, data);
            }

            return;
        }

        var updating = new UpdatingContext<TEntry>(candidate, data);

        foreach (var handler in handlers)
        {
            await handler.UpdatingAsync(updating);
        }
    }
}
