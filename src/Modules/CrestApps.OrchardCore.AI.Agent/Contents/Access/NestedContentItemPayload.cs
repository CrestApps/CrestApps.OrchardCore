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

        var nestedItems = new List<JsonObject>();

        AddNestedItems(contentItem, GetListNames(schemaDefinitions), nestedItems);

        return nestedItems;
    }

    /// <summary>
    /// Lists every stored content item in the lists that a payload replaces. A list in the payload replaces the stored one
    /// whole, with the items nested in its items. A part, a list or a zone that the payload leaves out keeps its items.
    /// </summary>
    /// <param name="storedItem">The JSON of the content item as it is stored.</param>
    /// <param name="payload">The JSON that is merged into it.</param>
    /// <param name="schemaDefinitions">The schemas of the parts and fields, which name the lists of other container parts.</param>
    /// <returns>The JSON of the stored nested content items.</returns>
    public static List<JsonObject> GetReplacedItems(JsonObject storedItem, JsonObject payload, IEnumerable<IContentSchemaDefinition> schemaDefinitions)
    {
        ArgumentNullException.ThrowIfNull(storedItem);
        ArgumentNullException.ThrowIfNull(payload);
        ArgumentNullException.ThrowIfNull(schemaDefinitions);

        var listNames = GetListNames(schemaDefinitions);
        var replacedItems = new List<JsonObject>();

        foreach (var (partName, storedPart) in storedItem)
        {
            if (storedPart is not JsonObject lists)
            {
                continue;
            }

            var sentParts = GetValues(payload, partName).OfType<JsonObject>().ToList();

            foreach (var (listName, storedList) in lists.Where(property => listNames.Contains(property.Key)))
            {
                var sentLists = sentParts.SelectMany(part => GetValues(part, listName)).ToList();

                if (storedList is JsonArray list && sentLists.Any(sent => sent is JsonArray))
                {
                    AddItems(list, listNames, replacedItems);
                }
                else if (storedList is JsonObject zones)
                {
                    foreach (var (zoneName, zone) in zones)
                    {
                        if (zone is JsonArray widgets && sentLists.OfType<JsonObject>().SelectMany(sent => GetValues(sent, zoneName)).Any(sent => sent is JsonArray))
                        {
                            AddItems(widgets, listNames, replacedItems);
                        }
                    }
                }
            }
        }

        return replacedItems;
    }

    /// <summary>
    /// Determines whether the JSON has the same property twice in a different case, at any depth.
    /// </summary>
    /// <param name="node">The JSON.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public static bool HasRepeatedProperty(JsonNode node)
    {
        return node switch
        {
            JsonObject item => item.Select(property => property.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count() != item.Count || item.Any(property => HasRepeatedProperty(property.Value)),
            JsonArray list => list.Any(HasRepeatedProperty),
            _ => false,
        };
    }

    private static HashSet<string> GetListNames(IEnumerable<IContentSchemaDefinition> schemaDefinitions)
    {
        return schemaDefinitions
            .OfType<IContainedContentPartSchemaDefinition>()
            .Select(definition => definition.NestedItemsPropertyName)
            .Concat(_listNames)
            .Where(name => !string.IsNullOrEmpty(name))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private static void AddNestedItems(JsonObject contentItem, HashSet<string> listNames, List<JsonObject> nestedItems)
    {
        var lists = contentItem
            .Select(property => property.Value)
            .OfType<JsonObject>()
            .SelectMany(part => part)
            .Where(property => listNames.Contains(property.Key))
            .SelectMany(property => GetLists(property.Value));

        foreach (var list in lists)
        {
            AddItems(list, listNames, nestedItems);
        }
    }

    private static void AddItems(JsonArray list, HashSet<string> listNames, List<JsonObject> nestedItems)
    {
        foreach (var nestedItem in list.OfType<JsonObject>())
        {
            nestedItems.Add(nestedItem);

            AddNestedItems(nestedItem, listNames, nestedItems);
        }
    }

    /// <summary>
    /// Gets the lists of nested content items in the value of a list property. A widgets list part holds one list for each
    /// of its zones.
    /// </summary>
    /// <param name="value">The value of the property.</param>
    /// <returns>The lists.</returns>
    public static IEnumerable<JsonArray> GetLists(JsonNode value)
    {
        return value switch
        {
            JsonArray list => [list],
            JsonObject zones => zones.Select(zone => zone.Value).OfType<JsonArray>(),
            _ => [],
        };
    }

    // A payload can hold the same property twice in a different case.
    private static IEnumerable<JsonNode> GetValues(JsonObject item, string propertyName)
    {
        return item
            .Where(property => string.Equals(property.Key, propertyName, StringComparison.OrdinalIgnoreCase))
            .Select(property => property.Value);
    }
}
