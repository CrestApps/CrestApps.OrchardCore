using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Settings;
using CrestApps.OrchardCore.AI.Agent.Contents.Access;
using CrestApps.OrchardCore.AI.Agent.Flows;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Flows.Models;
using OrchardCore.Json;

namespace CrestApps.OrchardCore.AI.Agent.Contents;

internal sealed class ContentItemPreparationService
{
    private const string TitlePartName = "TitlePart";

    private const string FlowMetadataName = nameof(FlowMetadata);

    private static readonly JsonMergeSettings _updateJsonMergeSettings = new()
    {
        MergeArrayHandling = MergeArrayHandling.Replace,
    };

    private readonly IContentManager _contentManager;
    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly DocumentJsonSerializerOptions _jsonSerializerOptions;
    private readonly IEnumerable<IContentSchemaDefinition> _schemaDefinitions;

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

        return PrepareAsync(contentDefinition, contentItemNode, existingContentItem, false, new Dictionary<string, ContentItem>(StringComparer.OrdinalIgnoreCase), cancellationToken);
    }

    /// <summary>
    /// Prepares a copy of the content item, to validate it before anything is saved. It uses copies of the stored items the
    /// payload names, so it asks for no draft, and changes neither them nor the payload.
    /// </summary>
    /// <param name="contentDefinition">The content type of the content item.</param>
    /// <param name="contentItemNode">The payload.</param>
    /// <param name="existingContentItem">The stored item, or <see langword="null"/> for a new one.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The copy, which is never saved.</returns>
    public ValueTask<ContentItem> PrepareCopyAsync(
        ContentTypeDefinition contentDefinition,
        JsonObject contentItemNode,
        ContentItem existingContentItem = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(contentDefinition);
        ArgumentNullException.ThrowIfNull(contentItemNode);

        return PrepareAsync(contentDefinition, contentItemNode.DeepClone().AsObject(), Copy(existingContentItem), true, new Dictionary<string, ContentItem>(StringComparer.OrdinalIgnoreCase), cancellationToken);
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

        return PrepareNestedContentItemsAsync(contentDefinition, contentItemNode, false, replacedItems, cancellationToken);
    }

    /// <summary>
    /// Says why the items nested in a payload cannot be prepared. Preparing them writes into the draft of every content item
    /// of its own that the payload names, so the tools ask this first. It changes nothing.
    /// </summary>
    /// <param name="contentDefinition">The content type of the content item.</param>
    /// <param name="contentItemNode">The payload.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The reason, or <see langword="null"/> when they can be prepared.</returns>
    public async ValueTask<string> GetErrorAsync(
        ContentTypeDefinition contentDefinition,
        JsonObject contentItemNode,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(contentDefinition);
        ArgumentNullException.ThrowIfNull(contentItemNode);

        if (!CanRead(contentItemNode))
        {
            return "a value in contentItem has the wrong type.";
        }

        var contentItemIds = NestedContentItemPayload.GetNestedItems(contentItemNode, _schemaDefinitions)
            .Select(item => TryGetString(item, nameof(ContentItem.ContentItemId), out var contentItemId) ? contentItemId : null)
            .Where(contentItemId => !string.IsNullOrWhiteSpace(contentItemId))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var contentTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (contentItemIds.Count > 0)
        {
            foreach (var contentItem in await _contentManager.GetAsync(contentItemIds, VersionOptions.Latest))
            {
                contentTypes[contentItem.ContentItemId] = contentItem.ContentType;
            }
        }

        return await GetNestedErrorAsync(contentDefinition, contentItemNode, contentTypes, cancellationToken);
    }

    /// <summary>
    /// Settles the title that a payload gives a content item: its title, or its display text when that is the one that is
    /// new. The two stay the same, so the title part of the payload gets it too.
    /// </summary>
    /// <param name="contentDefinition">The content type of the content item.</param>
    /// <param name="contentItemNode">The payload, before it is merged.</param>
    /// <param name="storedTitle">The title of the stored item, or <see langword="null"/> when it has none.</param>
    /// <param name="storedDisplayText">The display text of the stored item, or <see langword="null"/> when it has none.</param>
    /// <returns>The title, or <see langword="null"/> when the payload gives none.</returns>
    public static string SettleTitle(ContentTypeDefinition contentDefinition, JsonObject contentItemNode, string storedTitle, string storedDisplayText)
    {
        ArgumentNullException.ThrowIfNull(contentDefinition);
        ArgumentNullException.ThrowIfNull(contentItemNode);

        var title = GetTitle(contentItemNode);
        var displayText = NestedContentItemTree.GetString(contentItemNode, nameof(ContentItem.DisplayText));

        // A payload that is a changed copy of the stored item has both texts, and at most one of them is new. The stored two
        // can differ, and then the title is the one to keep.
        if (string.IsNullOrEmpty(displayText) ||
            (!string.IsNullOrEmpty(title) && (title != storedTitle || displayText == storedDisplayText)))
        {
            return title;
        }

        if (contentDefinition.Parts?.Any(part => part.PartDefinition?.Name == TitlePartName) == true)
        {
            if (contentItemNode[TitlePartName] is not JsonObject titlePart)
            {
                titlePart = [];
                contentItemNode[TitlePartName] = titlePart;
            }

            titlePart["Title"] = displayText;
        }

        return displayText;
    }

    /// <summary>
    /// Gets the title of a content item from its title part.
    /// </summary>
    /// <param name="contentItemNode">The JSON of the content item.</param>
    /// <returns>The title, or <see langword="null"/> when the content item has none.</returns>
    public static string GetTitle(JsonObject contentItemNode)
        => contentItemNode[TitlePartName] is JsonObject titlePart ? NestedContentItemTree.GetString(titlePart, "Title") : null;

    private async ValueTask<ContentItem> PrepareAsync(
        ContentTypeDefinition contentDefinition,
        JsonObject contentItemNode,
        ContentItem existingContentItem,
        bool isCopy,
        Dictionary<string, ContentItem> replacedItems,
        CancellationToken cancellationToken)
    {
        var contentType = contentDefinition.Name;
        var contentItemId = GetStringPropertyValue(contentItemNode, nameof(ContentItem.ContentItemId));
        var contentItem = existingContentItem;
        string storedTitle = null;
        string storedDisplayText = null;

        if (contentItem is null && !string.IsNullOrWhiteSpace(contentItemId))
        {
            contentItem = isCopy
                ? Copy(await _contentManager.GetAsync(contentItemId, VersionOptions.Latest))
                : await _contentManager.GetAsync(contentItemId, VersionOptions.DraftRequired);

            // The payload can't change the content type of a content item of its own, so that type says which lists it has.
            if (contentItem is not null && !string.Equals(contentItem.ContentType, contentType, StringComparison.OrdinalIgnoreCase))
            {
                contentDefinition = await GetContentDefinitionAsync(contentItem.ContentType);
            }
        }

        var isUpdate = contentItem is not null;

        if (!isUpdate)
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
                storedTitle = GetTitle((JsonObject)replacedItem.Content);
                storedDisplayText = replacedItem.DisplayText;

                // Its place in the layout is no part of what it says, so a payload that leaves it out doesn't reset it.
                if (contentItemNode[FlowMetadataName] is null && ((JsonObject)replacedItem.Content)[FlowMetadataName] is { } flowMetadata)
                {
                    contentItemNode[FlowMetadataName] = flowMetadata.DeepClone();
                }
            }
        }
        else
        {
            storedTitle = GetTitle((JsonObject)contentItem.Content);
            storedDisplayText = contentItem.DisplayText;
            AddReplacedItems(JsonSerializer.SerializeToNode(contentItem, _jsonSerializerOptions.SerializerOptions).AsObject(), contentItemNode, replacedItems);
        }

        await PrepareNestedContentItemsAsync(contentDefinition, contentItemNode, isCopy, replacedItems, cancellationToken);

        var title = SettleTitle(contentDefinition, contentItemNode, storedTitle, storedDisplayText);
        var payloadModel = contentItemNode.Deserialize<ContentItem>(_jsonSerializerOptions.SerializerOptions);

        if (payloadModel is null)
        {
            throw new InvalidOperationException($"The content item payload for '{contentType}' could not be mapped to a content item.");
        }

        // The merge copies the owner and the author of the payload, and clears them and the display text when it leaves them
        // out. The owner decides who may change an item, so neither ever comes from the payload, for a new item either: that
        // is changeContentItemOwner's job, with its own permission.
        var owner = contentItem.Owner;
        var author = contentItem.Author;
        var displayText = title ?? contentItem.DisplayText;

        if (isUpdate)
        {
            contentItem.Merge(payloadModel, _updateJsonMergeSettings);
        }
        else
        {
            contentItem.Merge(payloadModel);
        }

        contentItem.Owner = owner;
        contentItem.Author = author;
        contentItem.DisplayText = title is null && string.IsNullOrEmpty(displayText)
            ? GetTitle((JsonObject)contentItem.Content)
            : displayText;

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

    private ContentItem Copy(ContentItem contentItem)
        => contentItem is null
            ? null
            : JsonSerializer.SerializeToNode(contentItem, _jsonSerializerOptions.SerializerOptions).Deserialize<ContentItem>(_jsonSerializerOptions.SerializerOptions);

    private async ValueTask PrepareNestedContentItemsAsync(
        ContentTypeDefinition contentDefinition,
        JsonObject contentItemNode,
        bool isCopy,
        Dictionary<string, ContentItem> replacedItems,
        CancellationToken cancellationToken)
    {
        foreach (var list in NestedContentItemList.GetAll(contentDefinition, contentItemNode, _schemaDefinitions))
        {
            await PrepareListAsync(list.Items, isCopy, replacedItems, cancellationToken);

            if (!list.IsFlow)
            {
                continue;
            }

            // The editor gives every widget of a Flow part these. Themes lay a widget out by its size, and squeeze one that has
            // none next to the others.
            foreach (var widget in list.Items.OfType<JsonObject>().Where(widget => widget[FlowMetadataName] is null))
            {
                widget[FlowMetadataName] = JObject.FromObject(new FlowMetadata());
            }
        }
    }

    private async ValueTask PrepareListAsync(
        JsonArray nestedItems,
        bool isCopy,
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
                isCopy,
                replacedItems,
                cancellationToken);

            nestedItems[index] = JsonSerializer.SerializeToNode(
                nestedContentItem,
                _jsonSerializerOptions.SerializerOptions);
        }
    }

    private async ValueTask<string> GetNestedErrorAsync(
        ContentTypeDefinition contentDefinition,
        JsonObject contentItemNode,
        Dictionary<string, string> contentTypes,
        CancellationToken cancellationToken)
    {
        foreach (var nestedItem in NestedContentItemList.GetAll(contentDefinition, contentItemNode, _schemaDefinitions).SelectMany(list => list.Items).OfType<JsonObject>())
        {
            if (!CanRead(nestedItem) || !TryGetString(nestedItem, nameof(ContentItem.ContentItemId), out var contentItemId) || !TryGetString(nestedItem, nameof(ContentItem.ContentType), out var contentType))
            {
                return "a value in a nested content item has the wrong type.";
            }

            var ownType = string.IsNullOrWhiteSpace(contentItemId) ? null : contentTypes.GetValueOrDefault(contentItemId);

            if (string.IsNullOrWhiteSpace(contentType) && ownType is null)
            {
                return "every nested content item must include its ContentType.";
            }

            // The payload can claim another content type for a content item of its own, which has to exist as well.
            foreach (var name in new[] { contentType, ownType }.Where(name => !string.IsNullOrWhiteSpace(name)))
            {
                if (await _contentDefinitionManager.GetTypeDefinitionAsync(name) is null)
                {
                    return $"there is no content type named '{name}', which a nested content item has.";
                }
            }

            var definition = await GetContentDefinitionAsync(ownType ?? contentType);

            // The type of a content item of its own can differ from the one the payload claims, or the payload claims none, so
            // the rules for the payload have not checked its parts against this one.
            var error = await ContentItemPayloadRules.FindMisplacedContentAsync(_contentDefinitionManager, definition, nestedItem) ??
                await GetNestedErrorAsync(definition, nestedItem, contentTypes, cancellationToken);

            if (error is not null)
            {
                return error;
            }
        }

        return null;
    }

    private bool CanRead(JsonObject contentItemNode)
    {
        try
        {
            return contentItemNode.Deserialize<ContentItem>(_jsonSerializerOptions.SerializerOptions) is not null;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or FormatException)
        {
            return false;
        }
    }

    private async ValueTask<ContentTypeDefinition> ResolveContentDefinitionAsync(JsonObject contentItemNode)
    {
        var contentType = GetStringPropertyValue(contentItemNode, nameof(ContentItem.ContentType));
        var contentItemId = GetStringPropertyValue(contentItemNode, nameof(ContentItem.ContentItemId));

        if (string.IsNullOrWhiteSpace(contentType) && !string.IsNullOrWhiteSpace(contentItemId))
        {
            var existingContentItem = await _contentManager.GetAsync(contentItemId, VersionOptions.Latest);

            contentType = existingContentItem?.ContentType;
        }

        if (string.IsNullOrWhiteSpace(contentType))
        {
            throw new InvalidOperationException("Nested content items must include a valid 'ContentType' value.");
        }

        return await GetContentDefinitionAsync(contentType);
    }

    private async ValueTask<ContentTypeDefinition> GetContentDefinitionAsync(string contentType)
        => await _contentDefinitionManager.GetTypeDefinitionAsync(contentType) ??
            throw new InvalidOperationException($"Invalid nested content type '{contentType}'.");

    private static string GetStringPropertyValue(JsonObject jsonObject, string propertyName)
    {
        if (!TryGetPropertyValue(jsonObject, propertyName, out var valueNode))
        {
            return null;
        }

        return valueNode?.GetValue<string>();
    }

    private static bool TryGetString(JsonObject jsonObject, string propertyName, out string value)
    {
        value = null;

        return !TryGetPropertyValue(jsonObject, propertyName, out var node) ||
            node is null ||
            (node is JsonValue text && text.TryGetValue(out value));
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
}
