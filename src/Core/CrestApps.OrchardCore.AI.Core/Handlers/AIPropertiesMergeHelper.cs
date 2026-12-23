using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Settings;

namespace CrestApps.OrchardCore.AI.Core.Handlers;

internal static class AIPropertiesMergeHelper
{
    /// <summary>
    /// Recursively merges named entries from <paramref name="existing"/> into <paramref name="current"/>.
    /// Arrays of objects that contain a <c>Name</c> property are merged by name, preserving
    /// entries from <paramref name="current"/> and adding missing ones from <paramref name="existing"/>.
    /// </summary>
    /// <param name="current">The current JSON object to merge into.</param>
    /// <param name="existing">The existing JSON object whose entries are merged when absent from <paramref name="current"/>.</param>
    public static void MergeNamedEntries(JsonObject current, JsonObject existing)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(existing);

        foreach (var (key, currentNode) in current)
        {
            if (!existing.TryGetPropertyValue(key, out var existingNode) ||
                currentNode is null ||
                existingNode is null)
            {
                continue;
            }

            if (currentNode is JsonObject currentObject && existingNode is JsonObject existingObject)
            {
                MergeNamedEntries(currentObject, existingObject);
                continue;
            }

            if (currentNode is not JsonArray currentArray || existingNode is not JsonArray existingArray)
            {
                continue;
            }

            if (!TryCreateNamedMap(currentArray, out var currentEntries) ||
                !TryCreateNamedMap(existingArray, out var existingEntries))
            {
                continue;
            }

            foreach (var (name, existingEntry) in existingEntries)
            {
                currentEntries.TryAdd(name, existingEntry);
            }

            current[key] = new JsonArray(currentEntries.Values.Select(node => node.DeepClone()).ToArray());
        }
    }

    /// <summary>
    /// Merges the properties a recipe or an API call brings into the ones of a record, matching their names in any letter
    /// case, as the store does when it reads the record again. A name written in another case would otherwise be kept beside
    /// the stored one: the checks made before saving, such as whether the record moves to another server, would read the
    /// stored one, and the next request the other.
    /// </summary>
    /// <param name="current">The properties of the record; they are not changed.</param>
    /// <param name="changes">The properties to merge into them; they are not changed.</param>
    /// <param name="settings">How arrays and <see langword="null"/> values are merged.</param>
    /// <returns>The merged properties, which are found in any letter case.</returns>
    public static Dictionary<string, object> Merge(IDictionary<string, object> current, JsonObject changes, JsonMergeSettings settings = null)
    {
        ArgumentNullException.ThrowIfNull(changes);

        var json = JsonSerializer.SerializeToNode(current)?.AsObject() ?? [];
        json.Merge(AlignNames(changes, json), settings);

        var merged = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

        foreach (var (name, value) in JsonSerializer.Deserialize<Dictionary<string, object>>(json) ?? [])
        {
            merged[name] = value;
        }

        return merged;
    }

    // Copies the changes with each name in the letter case of the stored one. Of two that differ only in case the last one
    // wins, as it does when the record is read.
    private static JsonObject AlignNames(JsonObject changes, JsonObject current)
    {
        var aligned = new JsonObject();

        foreach (var (name, value) in changes)
        {
            var key = FindName(current, name) ?? FindName(aligned, name) ?? name;

            aligned[key] = value is JsonObject child
                ? AlignNames(child, (current[key] as JsonObject) ?? [])
                : value?.DeepClone();
        }

        return aligned;
    }

    private static string FindName(JsonObject json, string name)
        => json.ContainsKey(name)
            ? name
            : json.Select(property => property.Key).LastOrDefault(key => string.Equals(key, name, StringComparison.OrdinalIgnoreCase));

    private static bool TryCreateNamedMap(JsonArray array, out Dictionary<string, JsonNode> entries)
    {
        entries = new Dictionary<string, JsonNode>(StringComparer.OrdinalIgnoreCase);

        foreach (var node in array)
        {
            if (node is not JsonObject item || TryGetName(item) is not { Length: > 0 } name)
            {
                entries = null;
                return false;
            }

            entries[name] = item;
        }

        return true;
    }

    private static string TryGetName(JsonObject item)
    {
        if (item.TryGetPropertyValue("Name", out var nameNode) ||
            item.TryGetPropertyValue("name", out nameNode))
        {
            return nameNode?.GetValue<string>()?.Trim();
        }

        return null;
    }
}
