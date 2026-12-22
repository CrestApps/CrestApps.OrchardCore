using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Agent.Flows;
using CrestApps.OrchardCore.Recipes.Core;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.Contents.Access;

/// <summary>
/// Checks what saving a content item needs, as its editor does: the permission to edit, and the one to publish unless the
/// item is saved as a draft. An existing item is checked on its latest version. A new one is checked as the Create page
/// checks it: on an item of that content type owned by the caller, which has no content item ID yet. The items nested in
/// the payload are checked too, changed or not: saving the payload writes each of them again.
/// </summary>
internal sealed class SaveContentItemPolicy : ContentItemToolPolicy
{
    private readonly IEnumerable<IContentSchemaDefinition> _schemaDefinitions;

    /// <summary>
    /// Initializes a new instance of the <see cref="SaveContentItemPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    /// <param name="schemaDefinitions">The schemas of the content parts and fields.</param>
    public SaveContentItemPolicy(
        IAuthorizationService authorizationService,
        IContentManager contentManager,
        IContentDefinitionManager contentDefinitionManager,
        IEnumerable<IContentSchemaDefinition> schemaDefinitions)
        : base(authorizationService, contentManager, contentDefinitionManager)
    {
        _schemaDefinitions = schemaDefinitions;
    }

    /// <inheritdoc/>
    public override Permission Permission => CommonPermissions.EditContent;

    /// <inheritdoc/>
    protected override async ValueTask<ContentItem> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        if (!ContentItemArgument.TryRead(context.Arguments, out var payload))
        {
            return null;
        }

        var contentItemId = ContentItemArgument.GetString(payload, nameof(ContentItem.ContentItemId));

        if (!string.IsNullOrWhiteSpace(contentItemId) && await ContentManager.GetAsync(contentItemId, VersionOptions.Latest) is { } contentItem)
        {
            return contentItem;
        }

        return await CreateNewItemAsync(context, ContentItemArgument.GetString(payload, nameof(ContentItem.ContentType)));
    }

    /// <inheritdoc/>
    protected override async Task<bool> IsAuthorizedAsync(AIToolAccessContext context, ContentItem record)
    {
        return await AuthorizationService.AuthorizeAsync(context.User, CommonPermissions.EditContent, record) &&
            (context.Arguments.GetFirstValueOrDefault("isDraft", false) || await AuthorizationService.AuthorizeAsync(context.User, CommonPermissions.PublishContent, record)) &&
            await MaySaveTheNestedItemsAsync(context, record);
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return "The contentItem argument must be a JSON object that names an existing content item the user may edit, or a content type they may create items of. Publishing it needs the permission to publish too. The user must also be allowed to edit each content item nested in it, or to create it when it is new. To keep nested items as they are, leave out the whole part of the top content item that holds them; an item missing from a list that is sent is removed. saveNestedContentItem, when available, changes one nested item without the others. Use listContentTypesDefinitions to find the content types; a new content type is created before its first item.";
    }

    // Checks the stored items, never what the payload says about them: an owner or a content type in it can be made up.
    private async Task<bool> MaySaveTheNestedItemsAsync(AIToolAccessContext context, ContentItem record)
    {
        if (!ContentItemArgument.TryRead(context.Arguments, out var payload))
        {
            return false;
        }

        var nestedItems = NestedContentItemPayload.GetNestedItems(payload, _schemaDefinitions);

        if (nestedItems.Count == 0)
        {
            return true;
        }

        var storedItems = GetStoredNestedItems(context, record);

        // The tool also takes an ID for a content item of its own, wherever that item is, and writes the payload into its
        // draft. That is an edit of that item, so it is needed whether or not the content type is securable.
        foreach (var contentItemId in nestedItems.SelectMany(item => GetStrings(item, nameof(ContentItem.ContentItemId))).Distinct(StringComparer.Ordinal))
        {
            if (await ContentManager.GetAsync(contentItemId, VersionOptions.Latest) is not { } contentItem)
            {
                continue;
            }

            if (!await AuthorizationService.AuthorizeAsync(context.User, CommonPermissions.EditContent, contentItem))
            {
                return false;
            }

            storedItems.Add(contentItem);
            storedItems.AddRange(GetStoredNestedItems(context, contentItem));
        }

        foreach (var nestedItem in nestedItems)
        {
            var contentItemIds = GetStrings(nestedItem, nameof(ContentItem.ContentItemId));
            var matches = storedItems.Where(item => contentItemIds.Contains(item.ContentItemId, StringComparer.OrdinalIgnoreCase)).ToList();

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

    private List<ContentItem> GetStoredNestedItems(AIToolAccessContext context, ContentItem contentItem)
    {
        return NestedContentItemPayload.GetNestedItems(NestedContentItemTree.ToJson(context.Services, contentItem), _schemaDefinitions)
            .Select(item => NestedContentItemTree.ToContentItem(context.Services, item))
            .ToList();
    }

    // A payload can hold the same property twice in a different case, and readers do not agree on which one counts.
    private static List<string> GetStrings(JsonObject item, string propertyName)
    {
        return item
            .Where(property => string.Equals(property.Key, propertyName, StringComparison.OrdinalIgnoreCase))
            .Select(property => property.Value is JsonValue value && value.TryGetValue<string>(out var text) ? text : null)
            .Where(text => !string.IsNullOrWhiteSpace(text))
            .ToList();
    }
}
