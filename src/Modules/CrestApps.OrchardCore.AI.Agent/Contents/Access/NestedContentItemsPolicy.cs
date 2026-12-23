using System.Text.Json.Nodes;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Agent.Flows;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Contents;

namespace CrestApps.OrchardCore.AI.Agent.Contents.Access;

/// <summary>
/// The base of the policies of the tools that write a payload into a content item. It checks what the payload does to the
/// items nested in that item: the ones it saves, changed or not, because saving it writes each of them again, and the
/// stored ones it removes.
/// </summary>
internal abstract class NestedContentItemsPolicy : ContentItemToolPolicy
{
    private readonly IEnumerable<IContentSchemaDefinition> _schemaDefinitions;

    /// <summary>
    /// Initializes a new instance of the <see cref="NestedContentItemsPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    /// <param name="schemaDefinitions">The schemas of the content parts and fields.</param>
    protected NestedContentItemsPolicy(
        IAuthorizationService authorizationService,
        IContentManager contentManager,
        IContentDefinitionManager contentDefinitionManager,
        IEnumerable<IContentSchemaDefinition> schemaDefinitions)
        : base(authorizationService, contentManager, contentDefinitionManager)
    {
        _schemaDefinitions = schemaDefinitions;
    }

    /// <summary>
    /// Determines whether the caller may save the items nested in a payload, and remove the stored ones it leaves out.
    /// It checks the stored items, never what the payload says about them: an owner or a content type in it can be made up.
    /// </summary>
    /// <param name="context">The call.</param>
    /// <param name="record">The top content item, whose nested items the payload can name.</param>
    /// <param name="storedItem">The JSON of the stored item the payload is merged into, or <see langword="null"/> when the payload is a new nested item.</param>
    /// <param name="payload">The payload.</param>
    /// <returns><see langword="true"/> when the caller may do it.</returns>
    protected async Task<bool> MaySaveNestedItemsAsync(AIToolAccessContext context, ContentItem record, JsonObject storedItem, JsonObject payload)
    {
        var nestedItems = NestedContentItemPayload.GetNestedItems(payload, _schemaDefinitions);
        var replacedItems = storedItem is null
            ? []
            : NestedContentItemPayload.GetReplacedItems(storedItem, payload, _schemaDefinitions);

        if (nestedItems.Count == 0 && replacedItems.Count == 0)
        {
            return true;
        }

        var contentItemIds = nestedItems
            .SelectMany(item => GetStrings(item, nameof(ContentItem.ContentItemId)))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var storedItems = GetNestedItems(context, NestedContentItemTree.ToJson(context.Services, record));

        // The tools also take an ID for a content item of its own, wherever that item is, and write the payload into its
        // draft. That is an edit of that item, so it is needed whether or not the content type is securable.
        var ownItems = contentItemIds.Count == 0
            ? []
            : await ContentManager.GetAsync(contentItemIds, VersionOptions.Latest);

        foreach (var contentItem in ownItems)
        {
            if (!await AuthorizationService.AuthorizeAsync(context.User, CommonPermissions.EditContent, contentItem))
            {
                return false;
            }

            var ownItem = NestedContentItemTree.ToJson(context.Services, contentItem);

            storedItems.Add(contentItem);
            storedItems.AddRange(GetNestedItems(context, ownItem));

            foreach (var nestedItem in nestedItems.Where(item => HasId(item, contentItem.ContentItemId)))
            {
                replacedItems.AddRange(NestedContentItemPayload.GetReplacedItems(ownItem, nestedItem, _schemaDefinitions));
            }
        }

        // An item the payload has anywhere is kept or moved. The others in a list it replaces are removed. When the payload
        // has a property twice, only one of them is saved, so an item it has can still be removed.
        var isAmbiguous = NestedContentItemPayload.HasRepeatedProperty(payload);
        var removedItems = replacedItems
            .Select(item => NestedContentItemTree.ToContentItem(context.Services, item))
            .Where(item => isAmbiguous || !contentItemIds.Contains(item.ContentItemId, StringComparer.OrdinalIgnoreCase));

        return await MayRemoveAsync(context, removedItems) && await MaySaveAsync(context, nestedItems, storedItems);
    }

    /// <summary>
    /// Determines whether the caller may remove a nested item, which takes the items nested in it with it.
    /// </summary>
    /// <param name="context">The call.</param>
    /// <param name="nestedItem">The JSON of the nested item as it is stored.</param>
    /// <returns><see langword="true"/> when the caller may do it.</returns>
    protected Task<bool> MayRemoveNestedItemAsync(AIToolAccessContext context, JsonObject nestedItem)
        => MayRemoveAsync(context, [NestedContentItemTree.ToContentItem(context.Services, nestedItem), .. GetNestedItems(context, nestedItem)]);

    /// <summary>
    /// Gets the texts of a property, whatever the case of its name. A payload can hold the same property twice in a
    /// different case, and readers do not agree on which one counts.
    /// </summary>
    /// <param name="item">The JSON of the content item.</param>
    /// <param name="propertyName">The name of the property.</param>
    /// <returns>The texts.</returns>
    protected static List<string> GetStrings(JsonObject item, string propertyName)
    {
        return item
            .Where(property => string.Equals(property.Key, propertyName, StringComparison.OrdinalIgnoreCase))
            .Select(property => property.Value is JsonValue value && value.TryGetValue<string>(out var text) ? text : null)
            .Where(text => !string.IsNullOrWhiteSpace(text))
            .ToList();
    }

    private static bool HasId(JsonObject item, string contentItemId)
        => GetStrings(item, nameof(ContentItem.ContentItemId)).Contains(contentItemId, StringComparer.OrdinalIgnoreCase);

    private async Task<bool> MayRemoveAsync(AIToolAccessContext context, IEnumerable<ContentItem> removedItems)
    {
        foreach (var removedItem in removedItems)
        {
            if (!await IsNestedItemAuthorizedAsync(context, CommonPermissions.DeleteContent, removedItem))
            {
                return false;
            }
        }

        return true;
    }

    private async Task<bool> MaySaveAsync(AIToolAccessContext context, List<JsonObject> nestedItems, List<ContentItem> storedItems)
    {
        foreach (var nestedItem in nestedItems)
        {
            var matches = storedItems.Where(item => HasId(nestedItem, item.ContentItemId)).ToList();

            foreach (var match in matches)
            {
                if (!await IsNestedItemAuthorizedAsync(context, CommonPermissions.EditContent, match))
                {
                    return false;
                }
            }

            // A new nested item, or an existing one the payload turns into an item of another content type.
            foreach (var contentType in GetStrings(nestedItem, nameof(ContentItem.ContentType)))
            {
                if (!matches.Any(match => string.Equals(match.ContentType, contentType, StringComparison.OrdinalIgnoreCase)) &&
                    !await IsNestedItemAuthorizedAsync(context, CommonPermissions.EditContent, await CreateNewItemAsync(context, contentType)))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private List<ContentItem> GetNestedItems(AIToolAccessContext context, JsonObject contentItem)
    {
        return NestedContentItemPayload.GetNestedItems(contentItem, _schemaDefinitions)
            .Select(item => NestedContentItemTree.ToContentItem(context.Services, item))
            .ToList();
    }
}
