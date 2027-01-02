using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Agent.Flows;
using CrestApps.OrchardCore.Recipes.Core;
using OrchardCore.ContentManagement.Metadata.Models;

namespace CrestApps.OrchardCore.AI.Agent.Contents;

/// <summary>
/// A list of nested content items in the JSON of a content item.
/// </summary>
/// <param name="Items">The nested content items.</param>
/// <param name="IsStored">Whether the content item keeps its nested items in this list. The JSON of any other list is saved too, but no part reads it.</param>
/// <param name="IsFlow">Whether the list is that of a Flow part, whose widgets have an alignment and a size.</param>
internal sealed record NestedContentItemList(JsonArray Items, bool IsStored, bool IsFlow = false)
{
    private const string FlowPartName = "FlowPart";

    private const string WidgetsListPartName = "WidgetsListPart";

    // A list part has no list of its own: its items are content items of their own.
    private static readonly string[] _containerPartNames =
    [
        "BagPart",
        FlowPartName,
        "ListPart",
        WidgetsListPartName,
    ];

    private static readonly string[] _listNames =
    [
        "ContentItems",
        "Widgets",
    ];

    /// <summary>
    /// Gets the lists that <see cref="ContentItemPreparationService"/> prepares, in the order it does. They are found by the
    /// parts of the content type, whatever the case of the names, but a list is stored only under its exact names.
    /// </summary>
    /// <param name="definition">The content type of the content item, or <see langword="null"/> when it does not exist.</param>
    /// <param name="contentItem">The JSON of the content item.</param>
    /// <param name="schemaDefinitions">The schemas of the parts and fields, which name the lists of other container parts.</param>
    /// <returns>The lists.</returns>
    public static List<NestedContentItemList> GetAll(ContentTypeDefinition definition, JsonObject contentItem, IEnumerable<IContentSchemaDefinition> schemaDefinitions)
    {
        ArgumentNullException.ThrowIfNull(contentItem);
        ArgumentNullException.ThrowIfNull(schemaDefinitions);

        var lists = new List<NestedContentItemList>();

        foreach (var typePart in definition?.Parts ?? [])
        {
            var partName = typePart.PartDefinition?.Name;

            if (string.IsNullOrWhiteSpace(typePart.Name) ||
                string.IsNullOrWhiteSpace(partName) ||
                Find(contentItem, typePart.Name) is not { Value: JsonObject part } partProperty)
            {
                continue;
            }

            var registeredNames = schemaDefinitions
                .Where(schema => string.Equals(schema.Name, partName, StringComparison.OrdinalIgnoreCase))
                .OfType<IContainedContentPartSchemaDefinition>()
                .Select(schema => schema.NestedItemsPropertyName)
                .Distinct(StringComparer.Ordinal)
                .ToList();

            IEnumerable<string> listNames = registeredNames.Count > 0
                ? registeredNames
                : _containerPartNames.Contains(partName, StringComparer.OrdinalIgnoreCase)
                    ? _listNames
                    : [];

            foreach (var listName in listNames)
            {
                if (Find(part, listName) is not { } listProperty)
                {
                    continue;
                }

                var isStored = partProperty.Key == typePart.Name &&
                    listProperty.Key == listName &&
                    (registeredNames.Count > 0 || listName == GetStoredListName(partName));

                if (listProperty.Value is JsonArray items)
                {
                    lists.Add(new NestedContentItemList(items, isStored && partName != WidgetsListPartName, string.Equals(partName, FlowPartName, StringComparison.OrdinalIgnoreCase)));
                }
                else if (listProperty.Value is JsonObject zones)
                {
                    // A widgets list part holds one list for each of its zones. Its editor shows the zones in its settings only.
                    var zoneNames = NestedContentItemTree.GetZones(typePart).ToList();

                    lists.AddRange(zones
                        .Where(zone => zone.Value is JsonArray)
                        .Select(zone => new NestedContentItemList((JsonArray)zone.Value, isStored && partName == WidgetsListPartName && zoneNames.Contains(zone.Key))));
                }
            }
        }

        return lists;
    }

    private static string GetStoredListName(string partName)
    {
        return partName switch
        {
            "BagPart" => "ContentItems",
            FlowPartName or WidgetsListPartName => "Widgets",
            _ => null,
        };
    }

    private static KeyValuePair<string, JsonNode>? Find(JsonObject item, string propertyName)
    {
        foreach (var property in item)
        {
            if (string.Equals(property.Key, propertyName, StringComparison.OrdinalIgnoreCase))
            {
                return property;
            }
        }

        return null;
    }
}
