using System.Text.Json.Nodes;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Agent.Flows;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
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
            : (await ContentManager.GetAsync(contentItemIds, VersionOptions.Latest)).ToList();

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

        if (ownItems.Count > 0 && await FindsAnotherTextAsync(contentItemIds, storedItems))
        {
            return false;
        }

        // An item the payload keeps or moves stays the same item. The others in a list it replaces are removed. When the
        // payload has a property twice, or writes an item twice, only one of them is saved, so an item it has can still be
        // removed.
        var isAmbiguous = NestedContentItemPayload.HasRepeatedProperty(payload) ||
            nestedItems.Any(item => HasId(item, record.ContentItemId)) ||
            ownItems.Any(ownItem => nestedItems.Count(item => HasId(item, ownItem.ContentItemId)) > 1);

        var definition = await GetDefinitionAsync(GetStrings(storedItem ?? payload, nameof(ContentItem.ContentType)).FirstOrDefault());
        var keptTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        await AddKeptTypesAsync(definition, payload, true, ownItems, storedItems, keptTypes);

        var removedItems = replacedItems
            .Select(item => NestedContentItemTree.ToContentItem(context.Services, item))
            .Where(item => isAmbiguous || !IsKept(item, keptTypes));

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

    // An item that gets another content type is no longer the stored one: a type that is not securable needs no permission.
    private static bool IsKept(ContentItem item, Dictionary<string, string> keptTypes)
        => !string.IsNullOrEmpty(item.ContentItemId) &&
            keptTypes.TryGetValue(item.ContentItemId, out var contentType) &&
            string.Equals(contentType, item.ContentType, StringComparison.OrdinalIgnoreCase);

    // Some databases find an item by an ID that is another text, such as one that ends with a space, and so do the tools.
    // The rules here compare the texts, so they can't tell what the payload does to that item.
    private async Task<bool> FindsAnotherTextAsync(List<string> contentItemIds, List<ContentItem> storedItems)
    {
        foreach (var contentItemId in contentItemIds.Where(id => !storedItems.Any(item => string.Equals(item.ContentItemId, id, StringComparison.OrdinalIgnoreCase))))
        {
            if (await ContentManager.GetAsync(contentItemId, VersionOptions.Latest) is not null)
            {
                return true;
            }
        }

        return false;
    }

    // Adds the content type of each nested item that stays in a list of its parent, by its ID. The tools go through the same
    // lists in the same order, and use an ID once: the first item that has it is the stored one. An item in a list that no
    // part reads gets no content type here, because the parent doesn't show it any more.
    private async Task AddKeptTypesAsync(
        ContentTypeDefinition definition,
        JsonObject contentItem,
        bool isStored,
        List<ContentItem> ownItems,
        List<ContentItem> storedItems,
        Dictionary<string, string> keptTypes)
    {
        foreach (var list in NestedContentItemList.GetAll(definition, contentItem, _schemaDefinitions))
        {
            foreach (var nestedItem in list.Items.OfType<JsonObject>())
            {
                // The content type of a content item of its own never changes. Without a type, the tools save nothing.
                var ownItem = ownItems.Find(item => HasId(nestedItem, item.ContentItemId));
                var contentType = ownItem?.ContentType ??
                    GetStrings(nestedItem, nameof(ContentItem.ContentType)).FirstOrDefault() ??
                    storedItems.Find(item => HasId(nestedItem, item.ContentItemId))?.ContentType;
                var isKept = isStored && list.IsStored;

                if (GetStrings(nestedItem, nameof(ContentItem.ContentItemId)).FirstOrDefault() is { } contentItemId)
                {
                    keptTypes.TryAdd(contentItemId, isKept ? contentType : null);
                }

                await AddKeptTypesAsync(await GetDefinitionAsync(contentType), nestedItem, isKept || ownItem is not null, ownItems, storedItems, keptTypes);
            }
        }
    }

    private async Task<ContentTypeDefinition> GetDefinitionAsync(string contentType)
        => string.IsNullOrEmpty(contentType) ? null : await ContentDefinitionManager.GetTypeDefinitionAsync(contentType.Trim());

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
