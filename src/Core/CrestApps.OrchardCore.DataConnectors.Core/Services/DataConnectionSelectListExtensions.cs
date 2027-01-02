using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.DataConnectors.Core.Services;

/// <summary>
/// Builds the drop-down a feature's settings choose a data connection on.
/// </summary>
public static class DataConnectionSelectListExtensions
{
    /// <summary>
    /// Lists the connections of some connectors as the choices of a drop-down.
    /// </summary>
    /// <param name="connections">The connections.</param>
    /// <param name="connectorNames">The technical names of the connectors the feature can read.</param>
    /// <param name="selectedId">The connection chosen now, if any.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The choices.</returns>
    public static async Task<List<SelectListItem>> GetSelectListAsync(this IDataConnectionResolver connections, IEnumerable<string> connectorNames, string selectedId = null, CancellationToken cancellationToken = default)
        => [.. (await connections.ListAsync(connectorNames, cancellationToken)).Select(connection => new SelectListItem(
            string.IsNullOrWhiteSpace(connection.DisplayText) ? connection.Name : connection.DisplayText,
            connection.ItemId,
            connection.ItemId == selectedId))];
}
