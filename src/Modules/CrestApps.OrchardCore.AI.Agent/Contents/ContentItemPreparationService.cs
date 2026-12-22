using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Settings;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Json;

namespace CrestApps.OrchardCore.AI.Agent.Contents;

internal sealed class ContentItemPreparationService
{
    private static readonly JsonMergeSettings _updateJsonMergeSettings = new()
    {
        MergeArrayHandling = MergeArrayHandling.Replace,
    };

    private static readonly string[] _fallbackNestedItemPropertyNames =
    [
        "ContentItems",
        "Widgets",
    ];

    private readonly IContentManager _contentManager;
    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly DocumentJsonSerializerOptions _jsonSerializerOptions;
    private readonly IEnumerable<IContentSchemaDefinition> _schemaDefinitions;

    private ILookup<string, IContainedContentPartSchemaDefinition> _containedPartSchemaDefinitions;

    public ContentItemPreparationService(
        IContentManager contentManager,
        IContentDefinitionManager contentDefinitionManager,
        IEnumerable<IContentSchemaDefinition> schemaDefinitions,
        IOptions<DocumentJsonSerializerOptions> jsonSerializerOptions)
    {
        _contentManager = contentManager;
        _contentDefinitionManager = contentDefinitionManager;
        _jsonSerializerOptions = jsonSerializerOptions.Value;
        _schemaDefinitions = schemaDefinitions;
    }

    /// <summary>
    /// Builds a content item from a payload.
    /// </summary>
    /// <remarks>
    /// The payload comes from a model, and only the top content item was checked against the caller's permissions. So no
    /// content item is ever loaded by an ID the payload names: a nested item keeps its ID only when it is already inside
    /// <paramref name="existingContentItem"/>, and is a new item otherwise. The owner and the author never come from the
    /// payload either, at any level: changing them needs a permission of its own.
    /// </remarks>
    /// <param name="contentDefinition">The content type of the payload.</param>
    /// <param name="contentItemNode">The payload.</param>
    /// <param name="existingContentItem">The content item to update, which the caller may edit, or <see langword="null"/> for a new one.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The content item.</returns>
    public async ValueTask<ContentItem> PrepareAsync(
        ContentTypeDefinition contentDefinition,
        JsonObject contentItemNode,
        ContentItem existingContentItem = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(contentDefinition);
        ArgumentNullException.ThrowIfNull(contentItemNode);

        var existingNestedItems = new Dictionary<string, NestedItemIdentity>(StringComparer.OrdinalIgnoreCase);

        if (existingContentItem is not null)
        {
            CollectNestedItems((JsonObject)existingContentItem.Content, existingNestedItems);
        }

        return await PrepareAsync(contentDefinition, contentItemNode, existingContentItem, null, existingNestedItems, cancellationToken);
    }

    private async ValueTask<ContentItem> PrepareAsync(
        ContentTypeDefinition contentDefinition,
        JsonObject contentItemNode,
        ContentItem existingContentItem,
        NestedItemIdentity existingNestedItem,
        Dictionary<string, NestedItemIdentity> existingNestedItems,
        CancellationToken cancellationToken)
    {
        var contentType = contentDefinition.Name;
        var contentItem = existingContentItem ?? await _contentManager.NewAsync(contentType);

        if (existingNestedItem is not null)
        {
            contentItem.ContentItemId = existingNestedItem.ContentItemId;
            contentItem.Owner = existingNestedItem.Owner;
            contentItem.Author = existingNestedItem.Author;
        }

        var owner = contentItem.Owner;
        var author = contentItem.Author;

        await PrepareNestedContentItemsAsync(contentDefinition, contentItemNode, existingNestedItems, cancellationToken);

        var payloadModel = contentItemNode.Deserialize<ContentItem>(_jsonSerializerOptions.SerializerOptions);

        if (payloadModel is null)
        {
            throw new InvalidOperationException($"The content item payload for '{contentType}' could not be mapped to a content item.");
        }

        if (existingContentItem is not null)
        {
            contentItem.Merge(payloadModel, _updateJsonMergeSettings);
        }
        else
        {
            contentItem.Merge(payloadModel);
        }

        // The merge copies the owner and the author of the payload, and clears them when it names none.
        contentItem.Owner = owner;
        contentItem.Author = author;

        return contentItem;
    }

    private async ValueTask PrepareNestedContentItemsAsync(
        ContentTypeDefinition contentDefinition,
        JsonObject contentItemNode,
        Dictionary<string, NestedItemIdentity> existingNestedItems,
        CancellationToken cancellationToken)
    {
        foreach (var container in GetContainedContentContainers(contentDefinition, contentItemNode))
        {
            if (!TryGetPropertyValue(contentItemNode, container.PartName, out var partNode) ||
                partNode is not JsonObject partObject ||
                !TryGetPropertyValue(partObject, container.NestedItemsPropertyName, out var nestedItemsNode))
            {
                continue;
            }

            // A widgets list keeps one list for each zone; the other containers have a single list.
            var lists = nestedItemsNode switch
            {
                JsonArray list => [list],
                JsonObject zones => zones.Select(zone => zone.Value).OfType<JsonArray>().ToArray(),
                _ => Array.Empty<JsonArray>(),
            };

            foreach (var nestedItems in lists)
            {
                await PrepareNestedContentItemsAsync(nestedItems, existingNestedItems, cancellationToken);
            }
        }
    }

    private async ValueTask PrepareNestedContentItemsAsync(
        JsonArray nestedItems,
        Dictionary<string, NestedItemIdentity> existingNestedItems,
        CancellationToken cancellationToken)
    {
        for (var index = 0; index < nestedItems.Count; index++)
        {
            if (nestedItems[index] is not JsonObject nestedItemNode)
            {
                continue;
            }

            // Each item is inside the parent once, so its identity is taken once.
            existingNestedItems.Remove(
                GetStringPropertyValue(nestedItemNode, nameof(ContentItem.ContentItemId)) ?? string.Empty,
                out var existingNestedItem);

            var nestedContentDefinition = await ResolveContentDefinitionAsync(nestedItemNode, existingNestedItem);
            var nestedContentItem = await PrepareAsync(
                nestedContentDefinition,
                nestedItemNode,
                null,
                existingNestedItem,
                existingNestedItems,
                cancellationToken);

            nestedItems[index] = JsonSerializer.SerializeToNode(
                nestedContentItem,
                _jsonSerializerOptions.SerializerOptions);
        }
    }

    private List<ContainedContentContainer> GetContainedContentContainers(
        ContentTypeDefinition contentDefinition,
        JsonObject contentItemNode)
    {
        var containers = new List<ContainedContentContainer>();

        _containedPartSchemaDefinitions = _schemaDefinitions
            .Where(definition => definition is IContainedContentPartSchemaDefinition && !string.IsNullOrWhiteSpace(definition.Name))
            .ToLookup(
                definition => definition.Name,
                definition => (IContainedContentPartSchemaDefinition)definition,
                StringComparer.OrdinalIgnoreCase);

        foreach (var part in contentDefinition.Parts ?? [])
        {
            if (string.IsNullOrWhiteSpace(part.Name) || string.IsNullOrWhiteSpace(part.PartDefinition?.Name))
            {
                continue;
            }

            var recipeSchemaDefinitions = _containedPartSchemaDefinitions[part.PartDefinition.Name];

            if (recipeSchemaDefinitions.Any())
            {
                foreach (var definition in recipeSchemaDefinitions)
                {
                    containers.Add(new ContainedContentContainer(part.Name, definition.NestedItemsPropertyName));
                }

                continue;
            }

            if (!TryGetPropertyValue(contentItemNode, part.Name, out var partNode) ||
                partNode is not JsonObject partObject ||
                !IsFallbackContainerPart(part.PartDefinition.Name))
            {
                continue;
            }

            foreach (var nestedItemPropertyName in _fallbackNestedItemPropertyNames)
            {
                if (TryGetPropertyValue(partObject, nestedItemPropertyName, out var nestedItemsNode) &&
                    nestedItemsNode is JsonArray or JsonObject)
                {
                    containers.Add(new ContainedContentContainer(part.Name, nestedItemPropertyName));
                }
            }
        }

        return containers;
    }

    private async ValueTask<ContentTypeDefinition> ResolveContentDefinitionAsync(JsonObject contentItemNode, NestedItemIdentity existingNestedItem)
    {
        var contentType = GetStringPropertyValue(contentItemNode, nameof(ContentItem.ContentType));

        if (string.IsNullOrWhiteSpace(contentType))
        {
            contentType = existingNestedItem?.ContentType;
        }

        if (string.IsNullOrWhiteSpace(contentType))
        {
            throw new InvalidOperationException("Nested content items must include a valid 'ContentType' value.");
        }

        var contentDefinition = await _contentDefinitionManager.GetTypeDefinitionAsync(contentType);

        if (contentDefinition is null)
        {
            throw new InvalidOperationException($"Invalid nested content type '{contentType}'.");
        }

        return contentDefinition;
    }

    /// <summary>
    /// Collects the content items nested at any depth in the data of a content item, by their ID.
    /// </summary>
    private static void CollectNestedItems(JsonNode node, Dictionary<string, NestedItemIdentity> nestedItems)
    {
        if (node is JsonArray array)
        {
            foreach (var item in array)
            {
                CollectNestedItems(item, nestedItems);
            }

            return;
        }

        if (node is not JsonObject jsonObject)
        {
            return;
        }

        var contentItemId = ReadString(jsonObject, nameof(ContentItem.ContentItemId));
        var contentType = ReadString(jsonObject, nameof(ContentItem.ContentType));

        if (!string.IsNullOrEmpty(contentItemId) && !string.IsNullOrEmpty(contentType))
        {
            nestedItems.TryAdd(contentItemId, new NestedItemIdentity(
                contentItemId,
                contentType,
                ReadString(jsonObject, nameof(ContentItem.Owner)),
                ReadString(jsonObject, nameof(ContentItem.Author))));
        }

        foreach (var property in jsonObject)
        {
            CollectNestedItems(property.Value, nestedItems);
        }
    }

    private static string ReadString(JsonObject jsonObject, string propertyName)
        => jsonObject[propertyName] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static bool IsFallbackContainerPart(string partDefinitionName) =>
        string.Equals(partDefinitionName, "BagPart", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(partDefinitionName, "FlowPart", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(partDefinitionName, "ListPart", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(partDefinitionName, "WidgetsListPart", StringComparison.OrdinalIgnoreCase);

    private static string GetStringPropertyValue(JsonObject jsonObject, string propertyName)
    {
        if (!TryGetPropertyValue(jsonObject, propertyName, out var valueNode))
        {
            return null;
        }

        return valueNode?.GetValue<string>();
    }

    private static bool TryGetPropertyValue(JsonObject jsonObject, string propertyName, out JsonNode value)
    {
        foreach (var property in jsonObject)
        {
            if (string.Equals(property.Key, propertyName, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;

                return true;
            }
        }

        value = null;

        return false;
    }

    private sealed record ContainedContentContainer(string PartName, string NestedItemsPropertyName);

    private sealed record NestedItemIdentity(string ContentItemId, string ContentType, string Owner, string Author);
}
