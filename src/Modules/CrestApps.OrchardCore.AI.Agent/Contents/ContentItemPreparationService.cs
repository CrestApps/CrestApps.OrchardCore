using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Settings;
using CrestApps.OrchardCore.AI.Agent.Contents.Access;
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

    public ValueTask<ContentItem> PrepareAsync(
        ContentTypeDefinition contentDefinition,
        JsonObject contentItemNode,
        ContentItem existingContentItem = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(contentDefinition);
        ArgumentNullException.ThrowIfNull(contentItemNode);

        return PrepareAsync(contentDefinition, contentItemNode, existingContentItem, new Dictionary<string, ContentItem>(StringComparer.OrdinalIgnoreCase), cancellationToken);
    }

    /// <summary>
    /// Prepares the items nested in a payload that is merged into a stored item, in place.
    /// </summary>
    /// <param name="contentDefinition">The content type of the stored item.</param>
    /// <param name="contentItemNode">The payload.</param>
    /// <param name="storedItemNode">The JSON of the stored item.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public ValueTask PrepareNestedItemsAsync(
        ContentTypeDefinition contentDefinition,
        JsonObject contentItemNode,
        JsonObject storedItemNode,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(contentDefinition);
        ArgumentNullException.ThrowIfNull(contentItemNode);
        ArgumentNullException.ThrowIfNull(storedItemNode);

        var replacedItems = new Dictionary<string, ContentItem>(StringComparer.OrdinalIgnoreCase);

        AddReplacedItems(storedItemNode, contentItemNode, replacedItems);

        return PrepareNestedContentItemsAsync(contentDefinition, contentItemNode, replacedItems, cancellationToken);
    }

    /// <summary>
    /// Gets the title of a content item, which is its display text too. The title part sets the display text of a content
    /// item of its own only, and the content editor shows the display text as the title of a nested one.
    /// </summary>
    /// <param name="contentItemNode">The JSON of the content item.</param>
    /// <returns>The title, or <see langword="null"/> when the content item has none.</returns>
    public static string GetTitle(JsonObject contentItemNode)
        => (contentItemNode["TitlePart"] as JsonObject)?["Title"] is JsonValue value && value.TryGetValue<string>(out var title) ? title : null;

    private async ValueTask<ContentItem> PrepareAsync(
        ContentTypeDefinition contentDefinition,
        JsonObject contentItemNode,
        ContentItem existingContentItem,
        Dictionary<string, ContentItem> replacedItems,
        CancellationToken cancellationToken)
    {
        var contentType = contentDefinition.Name;
        var contentItemId = GetStringPropertyValue(contentItemNode, nameof(ContentItem.ContentItemId));
        var contentItem = existingContentItem;
        var isUpdate = false;
        var isStored = false;

        if (contentItem is null && !string.IsNullOrWhiteSpace(contentItemId))
        {
            contentItem = await _contentManager.GetAsync(contentItemId, VersionOptions.DraftRequired);
            isUpdate = contentItem is not null;
        }

        if (contentItem is null)
        {
            contentItem = await _contentManager.NewAsync(contentType);

            // A nested item is stored in its parent, so the payload names one that is written again. It stays the same item,
            // of the same owner. An ID is used once: the editors need the IDs of the nested items to be unique.
            if (!string.IsNullOrWhiteSpace(contentItemId) && replacedItems.Remove(contentItemId, out var replacedItem))
            {
                contentItem.ContentItemId = replacedItem.ContentItemId;
                contentItem.Owner = replacedItem.Owner;
                contentItem.Author = replacedItem.Author;
                contentItem.CreatedUtc = replacedItem.CreatedUtc;
                isStored = true;
            }
        }
        else
        {
            isStored = true;
            AddReplacedItems(JsonSerializer.SerializeToNode(contentItem, _jsonSerializerOptions.SerializerOptions).AsObject(), contentItemNode, replacedItems);
        }

        await PrepareNestedContentItemsAsync(contentDefinition, contentItemNode, replacedItems, cancellationToken);

        var payloadModel = contentItemNode.Deserialize<ContentItem>(_jsonSerializerOptions.SerializerOptions);

        if (payloadModel is null)
        {
            throw new InvalidOperationException($"The content item payload for '{contentType}' could not be mapped to a content item.");
        }

        // The merge clears the owner, the author and the display text when the payload leaves them out. The owner of a stored
        // item decides who may change it, so the payload never changes it: that is changeContentItemOwner's job, with its own
        // permission.
        var owner = isStored
            ? contentItem.Owner
            : payloadModel.Owner ?? contentItem.Owner;
        var author = payloadModel.Author ?? contentItem.Author;
        var displayText = payloadModel.DisplayText ?? contentItem.DisplayText;

        if (isUpdate || existingContentItem is not null)
        {
            contentItem.Merge(payloadModel, _updateJsonMergeSettings);
        }
        else
        {
            contentItem.Merge(payloadModel);
        }

        contentItem.Owner = owner;
        contentItem.Author = author;
        contentItem.DisplayText = GetTitle((JsonObject)contentItem.Content) ?? displayText;

        return contentItem;
    }

    // The stored nested items that the payload writes again or removes, by their ID.
    private void AddReplacedItems(JsonObject storedItemNode, JsonObject contentItemNode, Dictionary<string, ContentItem> replacedItems)
    {
        foreach (var node in NestedContentItemPayload.GetReplacedItems(storedItemNode, contentItemNode, _schemaDefinitions))
        {
            var replacedItem = node.Deserialize<ContentItem>(_jsonSerializerOptions.SerializerOptions);

            if (!string.IsNullOrEmpty(replacedItem?.ContentItemId))
            {
                replacedItems.TryAdd(replacedItem.ContentItemId, replacedItem);
            }
        }
    }

    private async ValueTask PrepareNestedContentItemsAsync(
        ContentTypeDefinition contentDefinition,
        JsonObject contentItemNode,
        Dictionary<string, ContentItem> replacedItems,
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

            foreach (var nestedItems in NestedContentItemPayload.GetLists(nestedItemsNode))
            {
                await PrepareListAsync(nestedItems, replacedItems, cancellationToken);
            }
        }
    }

    private async ValueTask PrepareListAsync(
        JsonArray nestedItems,
        Dictionary<string, ContentItem> replacedItems,
        CancellationToken cancellationToken)
    {
        for (var index = 0; index < nestedItems.Count; index++)
        {
            if (nestedItems[index] is not JsonObject nestedItemNode)
            {
                continue;
            }

            var nestedContentDefinition = await ResolveContentDefinitionAsync(nestedItemNode);
            var nestedContentItem = await PrepareAsync(
                nestedContentDefinition,
                nestedItemNode,
                existingContentItem: null,
                replacedItems,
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

    private async ValueTask<ContentTypeDefinition> ResolveContentDefinitionAsync(JsonObject contentItemNode)
    {
        var contentType = GetStringPropertyValue(contentItemNode, nameof(ContentItem.ContentType));
        var contentItemId = GetStringPropertyValue(contentItemNode, nameof(ContentItem.ContentItemId));

        if (string.IsNullOrWhiteSpace(contentType) && !string.IsNullOrWhiteSpace(contentItemId))
        {
            var existingContentItem = await _contentManager.GetAsync(contentItemId, VersionOptions.DraftRequired);

            contentType = existingContentItem?.ContentType;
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
}
