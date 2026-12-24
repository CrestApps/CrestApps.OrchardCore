using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.Services;

namespace CrestApps.OrchardCore.AI.Mcp.Handlers;

/// <summary>
/// Tells whether a text can be read as the id of an MCP resource. The MCP settings list the exposed resources by id, so a
/// resource named after another one's id would be exposed with it by someone who may not change those settings. The admin
/// editor, recipes and the AI tools all ask here.
/// </summary>
internal static class McpResourceIds
{
    /// <summary>
    /// Determines whether a value is the id of a resource other than the given one. The id of a deleted resource may still
    /// be on the list, so anything that has the form of an id counts too.
    /// </summary>
    /// <param name="resources">The resources.</param>
    /// <param name="entry">The resource the value belongs to.</param>
    /// <param name="value">The name or URI.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when the value can be read as another resource's id.</returns>
    public static async Task<bool> IsAnotherResourceIdAsync(ICatalog<McpResource> resources, McpResource entry, string value, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(value) || string.Equals(value, entry.ItemId, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return IsIdForm(value.Trim()) ||
            (await resources.GetAllAsync(cancellationToken)).Any(resource => string.Equals(resource.ItemId, value.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    // The 26 characters ids are generated with: digits and lowercase letters without i, l, o and u.
    private static bool IsIdForm(string value)
        => value.Length == 26 && value.All(character => char.IsAsciiLetterOrDigit(character) && char.ToLowerInvariant(character) is not ('i' or 'l' or 'o' or 'u'));
}
