using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Recipes.Core;

namespace CrestApps.OrchardCore.AI.Agent.Contents.Access;

/// <summary>
/// Finds the content items nested in the JSON of a content item, for the check before the item is saved. It goes by the
/// shape of the JSON and not by the content type it claims, whatever the case of the property names and at any depth, so it
/// finds at least every nested item that <see cref="ContentItemPreparationService"/> prepares.
/// </summary>
internal static class NestedContentItemPayload
{
    // The lists of the Bag, Flow, List and widgets list parts.
    private static readonly string[] _listNames =
    [
        "ContentItems",
        "Widgets",
    ];

    /// <summary>
    /// Lists every content item nested in a content item, each followed by the ones nested in it.
    /// </summary>
    /// <param name="contentItem">The JSON of the content item.</param>
    /// <param name="schemaDefinitions">The schemas of the parts and fields, which name the lists of other container parts.</param>
    /// <returns>The JSON of the nested content items.</returns>
    public static List<JsonObject> GetNestedItems(JsonObject contentItem, IEnumerable<IContentSchemaDefinition> schemaDefinitions)
    {
        ArgumentNullException.ThrowIfNull(contentItem);
        ArgumentNullException.ThrowIfNull(schemaDefinitions);

        var listNames = schemaDefinitions
            .OfType<IContainedContentPartSchemaDefinition>()
            .Select(definition => definition.NestedItemsPropertyName)
            .Concat(_listNames)
            .Where(name => !string.IsNullOrEmpty(name))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var nestedItems = new List<JsonObject>();

        AddNestedItems(contentItem, listNames, nestedItems);

        return nestedItems;
    }

    private static void AddNestedItems(JsonObject contentItem, HashSet<string> listNames, List<JsonObject> nestedItems)
    {
        var lists = contentItem
            .Select(property => property.Value)
            .OfType<JsonObject>()
            .SelectMany(part => part)
            .Where(property => listNames.Contains(property.Key))
            .SelectMany(property => GetLists(property.Value));

        foreach (var nestedItem in lists.SelectMany(list => list.OfType<JsonObject>()))
        {
            nestedItems.Add(nestedItem);

            AddNestedItems(nestedItem, listNames, nestedItems);
        }
    }

    // A widgets list part holds one list for each of its zones.
    private static IEnumerable<JsonArray> GetLists(JsonNode value)
    {
        return value switch
        {
            JsonArray list => [list],
            JsonObject zones => zones.Select(zone => zone.Value).OfType<JsonArray>(),
            _ => [],
        };
    }
}
