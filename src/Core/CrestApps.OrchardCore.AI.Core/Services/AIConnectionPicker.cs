using CrestApps.Core;
using CrestApps.Core.AI.Connections;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// Lists the MCP or A2A connections of a picker and applies what is posted from it, with the same rule as the chat
/// interaction hub: a user sees, adds and removes only the connections the registered
/// <see cref="IAIConnectionSelectionFilter"/> instances let them use. A saved connection they may not use is not shown,
/// not even by name, and stays as it was saved.
/// </summary>
public static class AIConnectionPicker
{
    /// <summary>
    /// Gets the connections to show in a picker: the ones the user may use.
    /// </summary>
    /// <typeparam name="TConnection">The type of the connections.</typeparam>
    /// <param name="filters">The registered connection filters.</param>
    /// <param name="connectionType">The kind of connection, one of <see cref="AIConnectionSelectionTypes"/>.</param>
    /// <param name="connections">The connections that exist.</param>
    /// <param name="selectedIds">The saved connections, or <see langword="null"/> for none.</param>
    /// <returns>An entry for each connection the user may use, ordered by title.</returns>
    public static async Task<ToolEntry[]> GetEntriesAsync<TConnection>(
        IEnumerable<IAIConnectionSelectionFilter> filters,
        string connectionType,
        IEnumerable<TConnection> connections,
        IEnumerable<string> selectedIds)
        where TConnection : CatalogItem, IDisplayTextAwareModel
    {
        ArgumentNullException.ThrowIfNull(connections);

        var pickable = (await filters.FilterConnectionIdsAsync(connectionType, connections.Select(connection => connection.ItemId)))
            .ToHashSet(StringComparer.Ordinal);

        return GetEntries(connections.Where(connection => pickable.Contains(connection.ItemId)), selectedIds);
    }

    /// <summary>
    /// Gets the entries of the connections to show in a picker.
    /// </summary>
    /// <typeparam name="TConnection">The type of the connections.</typeparam>
    /// <param name="connections">The connections the user may see.</param>
    /// <param name="selectedIds">The saved connections, or <see langword="null"/> for none.</param>
    /// <returns>An entry for each connection, ordered by title.</returns>
    public static ToolEntry[] GetEntries<TConnection>(IEnumerable<TConnection> connections, IEnumerable<string> selectedIds)
        where TConnection : CatalogItem, IDisplayTextAwareModel
    {
        ArgumentNullException.ThrowIfNull(connections);

        var selected = new HashSet<string>(selectedIds ?? [], StringComparer.Ordinal);

        return [.. connections
            .Select(connection => new ToolEntry
            {
                ItemId = connection.ItemId,
                DisplayText = connection.DisplayText,
                IsSelected = selected.Contains(connection.ItemId),
            })
            .OrderBy(entry => entry.DisplayText)];
    }

    /// <summary>
    /// Applies the posted picker to the saved selection. A saved connection that no longer exists is dropped.
    /// </summary>
    /// <typeparam name="TConnection">The type of the connections.</typeparam>
    /// <param name="filters">The registered connection filters.</param>
    /// <param name="connectionType">The kind of connection, one of <see cref="AIConnectionSelectionTypes"/>.</param>
    /// <param name="connections">The connections that exist.</param>
    /// <param name="savedIds">The saved connections, or <see langword="null"/> for none.</param>
    /// <param name="posted">The posted entries, or <see langword="null"/> for none.</param>
    /// <returns>The connections to save.</returns>
    public static Task<string[]> ApplyAsync<TConnection>(
        IEnumerable<IAIConnectionSelectionFilter> filters,
        string connectionType,
        IEnumerable<TConnection> connections,
        IEnumerable<string> savedIds,
        IEnumerable<ToolEntry> posted)
        where TConnection : CatalogItem, IDisplayTextAwareModel
    {
        ArgumentNullException.ThrowIfNull(connections);

        var existing = connections.Select(connection => connection.ItemId).ToHashSet(StringComparer.Ordinal);

        return AIToolPickerSelection.ApplyConnectionIdsAsync(
            filters,
            connectionType,
            (savedIds ?? []).Where(existing.Contains),
            (posted ?? []).Where(entry => entry is not null && entry.IsSelected).Select(entry => entry.ItemId));
    }
}
