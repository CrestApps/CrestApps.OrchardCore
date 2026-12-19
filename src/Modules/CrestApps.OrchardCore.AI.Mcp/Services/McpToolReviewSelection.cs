using CrestApps.Core.AI.Mcp.Models;

namespace CrestApps.OrchardCore.AI.Mcp.Services;

/// <summary>
/// The value of a tool's checkbox on the tools page of a remote MCP connection: the hash of the tool the administrator
/// was shown and its name, so accepting pins what was reviewed even when the server changed the tool since.
/// </summary>
internal static class McpToolReviewSelection
{
    private const char _separator = ':';

    /// <summary>
    /// The most tools one post reviews; more are ignored.
    /// </summary>
    internal const int MaxSelected = 500;

    /// <summary>
    /// The longest tool name a post may name.
    /// </summary>
    internal const int MaxNameLength = 256;

    /// <summary>
    /// Creates the value of the checkbox of a tool.
    /// </summary>
    /// <param name="change">The tool as it was shown.</param>
    /// <returns>The value.</returns>
    public static string Create(McpToolPinChange change)
    {
        ArgumentNullException.ThrowIfNull(change);

        return change.State == McpToolPinState.Removed
            ? _separator + change.Name
            : change.Hash + _separator + change.Name;
    }

    /// <summary>
    /// Reads the tools an administrator selected.
    /// </summary>
    /// <param name="values">The values of the selected checkboxes.</param>
    /// <returns>The reviewed tools: a removed tool has no hash, and accepting it forgets its pin.</returns>
    public static IReadOnlyList<McpToolPinChange> Parse(IEnumerable<string> values)
    {
        var changes = new List<McpToolPinChange>();

        foreach (var value in (values ?? []).Take(MaxSelected))
        {
            var index = value?.IndexOf(_separator) ?? -1;

            if (index < 0 || index == value.Length - 1)
            {
                continue;
            }

            var hash = value[..index];
            var name = value[(index + 1)..];

            if (name.Length > MaxNameLength)
            {
                continue;
            }

            // A hash is the lower-case hexadecimal SHA-256 of the tool; anything else was not shown by this page.
            if (hash.Length > 0 && (hash.Length != 64 || !hash.All(char.IsAsciiHexDigitLower)))
            {
                continue;
            }

            changes.Add(hash.Length == 0
                ? new McpToolPinChange(name, McpToolPinState.Removed, null, null)
                : new McpToolPinChange(name, McpToolPinState.Accepted, null, hash));
        }

        return changes;
    }
}
