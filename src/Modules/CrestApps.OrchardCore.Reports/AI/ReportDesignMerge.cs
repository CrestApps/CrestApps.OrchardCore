using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Reports.Designer;
using CrestApps.OrchardCore.Reports.Designer.ViewModels;

namespace CrestApps.OrchardCore.Reports.AI;

/// <summary>
/// Keeps the settings a model leaves out when it changes a designed report or a report view. The designer has more
/// settings than a model usually sends back (column colors, links and table calculations, filter choices and Exclude,
/// header sorting, subtotals, reference lines, click actions...), and a list a tool receives replaces the stored list.
/// So an item the change gives with the id of a stored item (a column, a filter, a visual, a container, a named query)
/// starts from the stored item, and only the properties the change gives replace its values; an item with a new id is
/// taken as given, and an item the change leaves out of its list is removed, as in the designer.
/// </summary>
internal static class ReportDesignMerge
{
    /// <summary>
    /// Merges a query argument with the stored query: its columns and filters by id.
    /// </summary>
    /// <param name="incoming">The query the model sent.</param>
    /// <param name="existing">The stored query, or <see langword="null"/> for a new report.</param>
    /// <returns>The query to read.</returns>
    public static JsonElement? MergeQuery(JsonElement? incoming, ReportQueryDefinition existing)
    {
        if (existing is null || incoming is not { ValueKind: JsonValueKind.Object } value)
        {
            return incoming;
        }

        var query = JsonNode.Parse(value.GetRawText()).AsObject();

        MergeQuery(query, Serialize(existing) as JsonObject);

        return ToElement(query);
    }

    /// <summary>
    /// Merges a list argument with the stored list, by id.
    /// </summary>
    /// <typeparam name="T">The type of an item.</typeparam>
    /// <param name="incoming">The list the model sent.</param>
    /// <param name="existing">The stored list, or <see langword="null"/> for a new report.</param>
    /// <returns>The list to read.</returns>
    public static JsonElement? MergeList<T>(JsonElement? incoming, IEnumerable<T> existing)
    {
        if (existing is null || incoming is not { ValueKind: JsonValueKind.Array } value)
        {
            return incoming;
        }

        var items = MergeItems(JsonNode.Parse(value.GetRawText()).AsArray(), Serialize(existing) as JsonArray, mergeNested: null);

        return ToElement(items);
    }

    /// <summary>
    /// Merges the named queries argument with the stored ones, by id, and the query of each by its columns and filters.
    /// </summary>
    /// <param name="incoming">The named queries the model sent.</param>
    /// <param name="existing">The stored named queries, or <see langword="null"/> for a new report.</param>
    /// <returns>The named queries to read.</returns>
    public static JsonElement? MergeNamedQueries(JsonElement? incoming, IEnumerable<ReportNamedQuery> existing)
    {
        if (existing is null || incoming is not { ValueKind: JsonValueKind.Array } value)
        {
            return incoming;
        }

        var items = MergeItems(JsonNode.Parse(value.GetRawText()).AsArray(), Serialize(existing) as JsonArray, (merged, given, stored) =>
        {
            if (Find(given, "query") is { } key && given[key] is JsonObject givenQuery && Get(stored, "query") is JsonObject storedQuery)
            {
                var query = givenQuery.DeepClone().AsObject();

                MergeQuery(query, storedQuery);
                Set(merged, "query", query);
            }
        });

        return ToElement(items);
    }

    private static void MergeQuery(JsonObject query, JsonObject stored)
    {
        foreach (var name in new[] { "columns", "filters" })
        {
            if (Find(query, name) is { } key && query[key] is JsonArray items && Get(stored, name) is JsonArray storedItems)
            {
                query[key] = MergeItems(items, storedItems, mergeNested: null);
            }
        }
    }

    private static JsonArray MergeItems(JsonArray items, JsonArray storedItems, Action<JsonObject, JsonObject, JsonObject> mergeNested)
    {
        var storedById = new Dictionary<string, JsonObject>(StringComparer.Ordinal);

        foreach (var stored in storedItems?.OfType<JsonObject>() ?? [])
        {
            if (Id(stored) is { } id)
            {
                storedById.TryAdd(id, stored);
            }
        }

        var result = new JsonArray();

        foreach (var node in items)
        {
            if (node is not JsonObject item || Id(item) is not { } id || !storedById.TryGetValue(id, out var stored))
            {
                result.Add(node?.DeepClone());

                continue;
            }

            var merged = stored.DeepClone().AsObject();

            foreach (var (name, value) in item)
            {
                Set(merged, name, value?.DeepClone());
            }

            mergeNested?.Invoke(merged, item, stored);
            result.Add(merged);
        }

        return result;
    }

    private static string Id(JsonObject item)
        => Get(item, "id") is JsonValue value && value.TryGetValue<string>(out var id) && !string.IsNullOrWhiteSpace(id) ? id : null;

    private static string Find(JsonObject item, string name)
        => item?.Select(property => property.Key).FirstOrDefault(key => string.Equals(key, name, StringComparison.OrdinalIgnoreCase));

    private static JsonNode Get(JsonObject item, string name)
        => Find(item, name) is { } key ? item[key] : null;

    // Replaces a property whatever the case of its stored name, as the designer's JSON reads names in any case.
    private static void Set(JsonObject item, string name, JsonNode value)
    {
        if (Find(item, name) is { } key && !string.Equals(key, name, StringComparison.Ordinal))
        {
            item.Remove(key);
        }

        item[name] = value;
    }

    private static JsonNode Serialize<T>(T value)
        => JsonSerializer.SerializeToNode(value, ReportDesignerJson.Options);

    private static JsonElement ToElement(JsonNode node)
        => JsonSerializer.SerializeToElement(node, ReportDesignerJson.Options);
}
