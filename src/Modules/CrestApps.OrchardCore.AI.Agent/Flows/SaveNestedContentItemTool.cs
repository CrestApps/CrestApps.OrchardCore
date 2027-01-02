using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Settings;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Agent.Contents;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Flows.Models;

namespace CrestApps.OrchardCore.AI.Agent.Flows;

/// <summary>
/// Adds, updates or moves one content item nested in a content item's Flow, Bag or widgets list part, and saves the
/// parent through the content manager, as the content editor does.
/// </summary>
public sealed class SaveNestedContentItemTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveNestedContentItem";

    private const string FlowMetadataName = nameof(FlowMetadata);

    private const string WidgetMetadataName = "WidgetMetadata";

    private static readonly JsonMergeSettings _replaceArrays = new()
    {
        MergeArrayHandling = MergeArrayHandling.Replace,
    };

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "contentItemId": {
          "type": "string",
          "description": "The ID of the parent content item (ContentItemId), the page that holds the nested item."
        },
        "nestedContentItemId": {
          "type": "string",
          "description": "The ID of the nested item to update or move, from getContentItem with include nested. Leave it out to add a new nested item."
        },
        "contentItem": {
          "type": "object",
          "description": "The nested item's content, in the Orchard Core content item JSON shape. For a new nested item it must include ContentType. For an update, give only the parts and fields to change; arrays are replaced whole. Call getContentItemSchema for the nested content type first when it is available."
        },
        "part": {
          "type": "string",
          "description": "The name of the Flow, Bag or widgets list part that takes the nested item, for example FlowPart. Needed when the target has more than one such part. For a move, leave it out to keep the nested item in its list."
        },
        "zone": {
          "type": "string",
          "description": "For a widgets list part: the zone that takes the widget."
        },
        "parentNestedContentItemId": {
          "type": "string",
          "description": "The ID of the nested item that holds the target part, when the nested item goes inside another nested item. Leave it out when the target part is on the parent content item itself."
        },
        "afterId": {
          "type": "string",
          "description": "The ID of the nested item, in the target list, that this item goes right after, from getContentItem with include nested. An empty text puts it first. Leave it out to add at the end, or to keep an existing item where it is."
        },
        "isDraft": {
          "type": "boolean",
          "description": "Whether the parent content item is saved as a draft (default) or published at once."
        }
      },
      "required": [
        "contentItemId"
      ],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Adds, updates or moves a single widget or contained item inside a content item's Flow, Bag or widget-zone part without resending the rest of the page. Takes the parent item, the target part (and zone or parent nested item), an optional afterId, and the nested item's content. The parent is saved as a draft unless isDraft is false.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>()
    {
        ["Strict"] = false,
    };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        if (!arguments.TryGetFirstString("contentItemId", out var contentItemId))
        {
            return "The contentItemId argument is required.";
        }

        if (!AgentToolArguments.TryReadJsonObject(arguments, "contentItem", out var payload))
        {
            return "Nothing was saved: contentItem must be a JSON object.";
        }

        var hasAfter = arguments.TryGetFirstString("afterId", true, out var afterId);

        var isDraft = arguments.GetFirstValueOrDefault("isDraft", true);
        var contentItem = await services.GetRequiredService<IContentManager>().GetAsync(contentItemId, VersionOptions.Latest);

        if (contentItem is null)
        {
            return $"No content item with the ID '{contentItemId}' was found.";
        }

        var hasNestedId = arguments.TryGetFirstString("nestedContentItemId", out var nestedContentItemId);
        var hasPart = arguments.TryGetFirstString("part", out var partName);
        var hasZone = arguments.TryGetFirstString("zone", out var zone);
        var hasParent = arguments.TryGetFirstString("parentNestedContentItemId", out var parentNestedContentItemId);

        var contentDefinitionManager = services.GetRequiredService<IContentDefinitionManager>();
        var htmlNote = payload is null
            ? null
            : await SanitizedHtmlCheck.GetNoteAsync(services, payload, ContentItemEditAuthorization.GetString(payload, nameof(ContentItem.ContentType)));
        var root = NestedContentItemTree.ToJson(services, contentItem);
        var entries = await NestedContentItemTree.GetEntriesAsync(contentDefinitionManager, root);
        var changedParts = new List<string>();

        NestedContentItemContainer target;
        JsonObject nestedNode;
        string action;
        string error;
        int newPosition;

        if (hasNestedId)
        {
            var entry = NestedContentItemTree.Find(entries, nestedContentItemId);

            if (entry is null)
            {
                return $"Nothing was saved: content item '{contentItemId}' has no nested item with the ID '{nestedContentItemId}'. Use getContentItem with include nested to get the IDs.";
            }

            nestedNode = entry.Item;

            // An update may leave out the content type, which says where the HTML is.
            htmlNote ??= payload is null
                ? null
                : await SanitizedHtmlCheck.GetNoteAsync(services, payload, NestedContentItemTree.GetString(nestedNode, nameof(ContentItem.ContentType)));

            var nestedType = NestedContentItemTree.GetString(nestedNode, nameof(ContentItem.ContentType));
            var nestedDefinition = string.IsNullOrEmpty(nestedType)
                ? null
                : await contentDefinitionManager.GetTypeDefinitionAsync(nestedType);

            var updates = payload is not null;

            if (updates)
            {
                var payloadType = TakeString(payload, nameof(ContentItem.ContentType));

                if (payloadType is not null && !string.Equals(payloadType, nestedType, StringComparison.OrdinalIgnoreCase))
                {
                    return $"Nothing was saved: the nested item is a '{nestedType}' and its content type cannot be changed. Remove it and add a '{payloadType}' instead.";
                }

                if (nestedDefinition is null)
                {
                    return $"Nothing was saved: the content type '{nestedType}' of the nested item no longer exists.";
                }

                TakeString(payload, nameof(ContentItem.ContentItemId));

                // The owner decides who may change the nested item, so an update does not change it.
                TakeString(payload, nameof(ContentItem.Owner));
                payload[nameof(ContentItem.ContentType)] = nestedDefinition.Name;

                error = await ReadPayloadAsync(services, nestedDefinition, payload, cancellationToken);

                if (error is not null)
                {
                    return error;
                }
            }

            target = entry.Container;
            newPosition = entry.Position;

            var isFirst = false;
            JsonObject sibling = null;

            var moves = hasPart || hasZone || hasParent || hasAfter;

            if (moves)
            {
                if (hasPart || hasZone || hasParent)
                {
                    (target, error) = await ResolveTargetAsync(contentDefinitionManager, root, entries, parentNestedContentItemId, partName, zone);

                    if (error is not null)
                    {
                        return error;
                    }

                    if (IsInside(target.Owner, nestedNode))
                    {
                        return "Nothing was saved: a nested item cannot be moved into itself or into an item nested in it.";
                    }

                    if (!ReferenceEquals(target.Items, entry.Container.Items) && nestedDefinition is not null)
                    {
                        error = NestedContentItemTree.GetNotAllowedReason(target, nestedDefinition);

                        if (error is not null)
                        {
                            return $"Nothing was saved: {error}";
                        }
                    }
                }

                (isFirst, sibling, error) = FindSibling(target, nestedNode, hasAfter, afterId);

                if (error is not null)
                {
                    return error;
                }
            }

            if (!updates && !moves)
            {
                return "Nothing was saved: give contentItem to change the nested item, or afterId, part, zone or parentNestedContentItemId to move it.";
            }

            // Preparing the payload also changes the content items of their own that it names, so it comes after every check:
            // a call that is refused changes nothing.
            if (updates)
            {
                await ApplyPayloadAsync(services, nestedDefinition, nestedNode, payload, cancellationToken);
            }

            AddMetadata(target, nestedNode);

            if (moves)
            {
                newPosition = ContentItemListTree.PlaceAfter(entry, nestedNode, target, isFirst, sibling);
                changedParts.Add(entry.Container.TopLevelPartName);
            }

            changedParts.Add(target.TopLevelPartName);
            action = !moves
                ? "updated"
                : updates
                    ? "updatedAndMoved"
                    : "moved";
        }
        else
        {
            if (payload is null)
            {
                return "Nothing was saved: give contentItem with a ContentType to add a nested item, or nestedContentItemId to update or move one.";
            }

            var nestedType = TakeString(payload, nameof(ContentItem.ContentType));

            if (string.IsNullOrWhiteSpace(nestedType))
            {
                return "Nothing was saved: the contentItem of a new nested item must include ContentType.";
            }

            var nestedDefinition = await contentDefinitionManager.GetTypeDefinitionAsync(nestedType.Trim());

            if (nestedDefinition is null)
            {
                return $"Nothing was saved: there is no content type named '{nestedType}'.";
            }

            (target, error) = await ResolveTargetAsync(contentDefinitionManager, root, entries, parentNestedContentItemId, partName, zone);

            if (error is not null)
            {
                return error;
            }

            error = NestedContentItemTree.GetNotAllowedReason(target, nestedDefinition);

            if (error is not null)
            {
                return $"Nothing was saved: {error}";
            }

            // A new nested item gets its own ID; an ID in the payload would be read as an existing content item.
            TakeString(payload, nameof(ContentItem.ContentItemId));
            payload[nameof(ContentItem.ContentType)] = nestedDefinition.Name;

            error = await ReadPayloadAsync(services, nestedDefinition, payload, cancellationToken);

            if (error is not null)
            {
                return error;
            }

            // The item is not in the list yet, so there is none to compare the sibling with.
            var (isFirst, sibling, siblingError) = FindSibling(target, null, hasAfter, afterId);

            if (siblingError is not null)
            {
                return siblingError;
            }

            // As for an update, preparing the payload comes after every check.
            var nestedItem = await services.GetRequiredService<ContentItemPreparationService>().PrepareAsync(
                nestedDefinition,
                payload,
                cancellationToken: cancellationToken);

            nestedNode = NestedContentItemTree.ToJson(services, nestedItem);

            AddMetadata(target, nestedNode);

            newPosition = ContentItemListTree.PlaceAfter(null, nestedNode, target, isFirst, sibling);
            changedParts.Add(target.TopLevelPartName);
            action = "added";
        }

        var (saved, saveError) = await NestedContentItemTree.SaveAsync(services, contentItem.ContentItemId, root, changedParts, isDraft);

        if (saveError is not null)
        {
            return saveError;
        }

        return AgentToolResults.Json(new
        {
            saved = true,
            action,
            contentItemId = saved.ContentItemId,
            nestedContentItemId = NestedContentItemTree.GetString(nestedNode, nameof(ContentItem.ContentItemId)),
            contentType = NestedContentItemTree.GetString(nestedNode, nameof(ContentItem.ContentType)),
            part = target.PartName,
            zone = target.Zone,
            position = newPosition,
            parentNestedContentItemId = target.OwnerId,
            published = saved.Published,
            htmlNote,
            previewPath = isDraft ? ContentItemPreviewLink.GetPath(saved.ContentItemId) : null,
            note = isDraft
                ? "The change is in a draft of the parent content item. Publish the parent to make it live."
                : null,
        });
    }

    private static async Task ApplyPayloadAsync(IServiceProvider services, ContentTypeDefinition nestedDefinition, JsonObject nestedNode, JsonObject payload, CancellationToken cancellationToken)
    {
        var title = ContentItemPreparationService.SettleTitle(
            nestedDefinition,
            payload,
            ContentItemPreparationService.GetTitle(nestedNode),
            NestedContentItemTree.GetString(nestedNode, nameof(ContentItem.DisplayText)));

        await services.GetRequiredService<ContentItemPreparationService>().PrepareNestedItemsAsync(nestedDefinition, payload, nestedNode, cancellationToken);

        nestedNode.Merge(payload, _replaceArrays);

        // The content editor shows the display text as the title of a nested item.
        if (title is not null)
        {
            nestedNode[nameof(ContentItem.DisplayText)] = title;
        }
        else if (string.IsNullOrEmpty(NestedContentItemTree.GetString(nestedNode, nameof(ContentItem.DisplayText))) &&
            ContentItemPreparationService.GetTitle(nestedNode) is { } storedTitle)
        {
            nestedNode[nameof(ContentItem.DisplayText)] = storedTitle;
        }
    }

    /// <summary>
    /// Reads where in the target list the item goes: first (an empty afterId), right after a sibling, or, with no
    /// afterId, at the end or where it is.
    /// </summary>
    private static (bool First, JsonObject Sibling, string Error) FindSibling(NestedContentItemContainer target, JsonObject item, bool hasAfter, string afterId)
    {
        if (!hasAfter)
        {
            return (false, null, null);
        }

        if (string.IsNullOrWhiteSpace(afterId))
        {
            return (true, null, null);
        }

        var sibling = ContentItemListTree.FindSibling(target, afterId.Trim());

        if (sibling is null)
        {
            return (false, null, $"Nothing was saved: '{afterId}' is not a nested item of the target list. Use getContentItem with include nested to get the IDs, or leave afterId out to add at the end.");
        }

        if (ReferenceEquals(sibling, item))
        {
            return (false, null, "Nothing was saved: a nested item cannot be placed after itself.");
        }

        return (false, sibling, null);
    }

    /// <summary>
    /// Finds the one list the arguments name: on the parent content item, or on a nested item when one is given.
    /// </summary>
    private static async Task<(NestedContentItemContainer Container, string Error)> ResolveTargetAsync(
        IContentDefinitionManager contentDefinitionManager,
        JsonObject root,
        List<NestedContentItemEntry> entries,
        string parentNestedContentItemId,
        string partName,
        string zone)
    {
        var owner = root;
        string ownerId = null;
        string topLevelPartName = null;
        var depth = 1;

        if (!string.IsNullOrEmpty(parentNestedContentItemId))
        {
            var parent = NestedContentItemTree.Find(entries, parentNestedContentItemId);

            if (parent is null)
            {
                return (null, $"Nothing was saved: there is no nested item with the ID '{parentNestedContentItemId}'. Use getContentItem with include nested to get the IDs.");
            }

            owner = parent.Item;
            ownerId = NestedContentItemTree.GetString(parent.Item, nameof(ContentItem.ContentItemId));
            topLevelPartName = parent.Container.TopLevelPartName;
            depth = parent.Container.Depth + 1;
        }

        var containers = await NestedContentItemTree.GetContainersAsync(contentDefinitionManager, owner, ownerId, topLevelPartName, depth, true);
        var matches = containers
            .Where(container =>
                (string.IsNullOrEmpty(partName) || string.Equals(container.PartName, partName.Trim(), StringComparison.OrdinalIgnoreCase)) &&
                (string.IsNullOrEmpty(zone) || string.Equals(container.Zone, zone.Trim(), StringComparison.OrdinalIgnoreCase)))
            .ToList();

        if (matches.Count == 1)
        {
            return (matches[0], null);
        }

        var available = containers.Count == 0
            ? "It has no Flow, Bag or widgets list part."
            : $"Its lists are: {string.Join("; ", containers.Select(Describe))}.";

        return matches.Count == 0
            ? (null, $"Nothing was saved: the target has no list that matches the given part and zone. {available}")
            : (null, $"Nothing was saved: more than one list matches. Give the part, and the zone for a widgets list part. {available}");
    }

    private static string Describe(NestedContentItemContainer container)
    {
        return container.Zone is null
            ? $"part '{container.PartName}'"
            : $"part '{container.PartName}' zone '{container.Zone}'";
    }

    // Checks the payload, and then reads its local times.
    private static async Task<string> ReadPayloadAsync(
        IServiceProvider services,
        ContentTypeDefinition definition,
        JsonObject payload,
        CancellationToken cancellationToken)
    {
        // The alignment and position parts are welded to a nested item, so the content type does not define them.
        var shape = payload.DeepClone().AsObject();

        shape.Remove(FlowMetadataName);
        shape.Remove(WidgetMetadataName);

        var error = await ContentItemPayloadCheck.GetErrorAsync(services, definition, shape, "nested content item", "contentItem", cancellationToken);

        if (error is not null)
        {
            return error;
        }

        error = await services.GetRequiredService<ContentItemPreparationService>().GetErrorAsync(definition, payload, cancellationToken);

        return error is null
            ? await ContentItemDates.ToUtcAsync(services, payload, definition.Name)
            : $"Nothing was saved: {error}";
    }

    /// <summary>
    /// Gives a nested item that has none the part the editor welds to it: the alignment and size of a Flow widget, or the title
    /// and position settings of a zone widget.
    /// </summary>
    private static void AddMetadata(NestedContentItemContainer container, JsonObject nestedNode)
    {
        if (container.Kind == NestedContentItemTree.FlowKind)
        {
            FlowWidgetLayout.Complete(nestedNode);
        }

        if (container.Kind == NestedContentItemTree.WidgetZoneKind && nestedNode[WidgetMetadataName] is null)
        {
            nestedNode[WidgetMetadataName] = new JsonObject
            {
                ["RenderTitle"] = false,
            };
        }
    }

    private static bool IsInside(JsonNode node, JsonNode ancestor)
    {
        for (var current = node; current is not null; current = current.Parent)
        {
            if (ReferenceEquals(current, ancestor))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Removes a property from the payload, whatever its casing and also when it is there more than once, and returns the
    /// text of the first one.
    /// </summary>
    private static string TakeString(JsonObject payload, string name)
    {
        var keys = payload
            .Select(property => property.Key)
            .Where(propertyName => string.Equals(propertyName, name, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (keys.Count == 0)
        {
            return null;
        }

        var value = NestedContentItemTree.GetString(payload, keys[0]);

        foreach (var key in keys)
        {
            payload.Remove(key);
        }

        return value;
    }
}
