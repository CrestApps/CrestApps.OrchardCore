using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.Core.Support;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.AI.Recipes;

/// <summary>
/// Applies the JSON of a recipe onto a detached entry, so a recipe step can validate it before anything is saved.
/// </summary>
/// <remarks>
/// A handler that fails to read a value stops it, so an entry whose values can't all be read is not saved at all.
/// </remarks>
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
    /// <param name="logger">The logger the error of a handler is written to.</param>
    /// <returns>The updated copy, or <see langword="null"/> when a value can't be read.</returns>
    public static async ValueTask<T> ApplyAsync<T>(T entry, JsonObject data, IEnumerable<ICatalogEntryHandler<T>> handlers, ILogger logger)
        where T : CatalogItem, INameAwareModel, ICloneable<T>
    {
        try
        {
            var loaded = new LoadedContext<T>(entry);

            foreach (var handler in handlers)
            {
                // What a handler has to remember of the stored entry, such as the server of its key, must be readable too.
                await handler.LoadedAsync(loaded);
            }

            // A handler may change the JSON it is given, and the save reads it again.
            var updating = new UpdatingContext<T>(entry.Clone(), (JsonObject)data.DeepClone());

            foreach (var handler in handlers)
            {
                await handler.UpdatingAsync(updating);
            }

            return updating.Model;
        }
        catch (Exception exception)
        {
            LogUnreadable<T>(entry.Name, logger, exception);

            return null;
        }
    }

    /// <summary>
    /// Applies the JSON onto a new entry that is thrown away, to find out whether every handler can read it before the
    /// manager creates the entry from it. The JSON is left as it is.
    /// </summary>
    /// <typeparam name="T">The catalog entry type.</typeparam>
    /// <param name="entry">The new entry to throw away.</param>
    /// <param name="data">The JSON of the entry.</param>
    /// <param name="handlers">The handlers of the entry, from the scope its manager runs in.</param>
    /// <param name="logger">The logger the error of a handler is written to.</param>
    /// <returns><see langword="true"/> when every value can be read.</returns>
    public static async ValueTask<bool> CanReadAsync<T>(T entry, JsonObject data, IEnumerable<ICatalogEntryHandler<T>> handlers, ILogger logger)
        where T : CatalogItem
    {
        try
        {
            var initializing = new InitializingContext<T>(entry, data.DeepClone());

            foreach (var handler in handlers)
            {
                await handler.InitializingAsync(initializing);
            }

            return true;
        }
        catch (Exception exception)
        {
            LogUnreadable<T>(data[nameof(INameAwareModel.Name)]?.ToString(), logger, exception);

            return false;
        }
    }

    /// <summary>
    /// Returns whether the values that say which entry it is are text, and writes to the log when they aren't. A step reads
    /// them to find the entry, before any handler reads the rest.
    /// </summary>
    /// <typeparam name="T">The catalog entry type.</typeparam>
    /// <param name="data">The JSON of the entry.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="names">The names of the values. One that is missing is fine here.</param>
    /// <returns><see langword="true"/> when the step can go on with the entry.</returns>
    public static bool CanFind<T>(JsonObject data, ILogger logger, params string[] names)
    {
        if (names.All(name => data[name] is not { } value || value.GetValueKind() == JsonValueKind.String))
        {
            return true;
        }

        LogUnreadable<T>(data[nameof(INameAwareModel.Name)]?.ToString(), logger);

        return false;
    }

    /// <summary>
    /// Writes to the log that an entry of a recipe was not imported.
    /// </summary>
    /// <typeparam name="T">The catalog entry type.</typeparam>
    /// <param name="name">The name of the entry.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The error of the handler, if there is one.</param>
    public static void LogUnreadable<T>(string name, ILogger logger, Exception exception = null)
        => logger.LogError(exception, "The {RecordType} '{RecordName}' was not imported, because one of its values can't be read.", typeof(T).Name, name.SanitizeLogValue());
}
