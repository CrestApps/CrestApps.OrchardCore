using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.Extensions;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.AI.Recipes;

/// <summary>
/// Applies the JSON of a recipe onto a copy of a stored entry, so a recipe step can validate an update before it changes
/// the entry.
/// </summary>
internal static class DetachedCatalogUpdate
{
    /// <summary>
    /// Copies a stored entry and applies the JSON onto the copy through the entry's handlers, the way its manager does when
    /// the update is saved. The entry and the JSON are left as they are.
    /// </summary>
    /// <typeparam name="T">The catalog entry type.</typeparam>
    /// <param name="entry">The stored entry.</param>
    /// <param name="data">The JSON of the entry.</param>
    /// <param name="handlers">The handlers of the entry, from the scope its manager runs in.</param>
    /// <param name="logger">The logger the errors of the handlers are written to.</param>
    /// <returns>The updated copy.</returns>
    public static async ValueTask<T> ApplyAsync<T>(T entry, JsonObject data, IEnumerable<ICatalogEntryHandler<T>> handlers, ILogger logger)
        where T : CatalogItem, ICloneable<T>
    {
        // A handler may change the JSON it is given, and the save reads it again.
        var context = new UpdatingContext<T>(entry.Clone(), (JsonObject)data.DeepClone());

        await handlers.InvokeAsync((handler, updating) => handler.UpdatingAsync(updating), context, logger);

        return context.Model;
    }
}
