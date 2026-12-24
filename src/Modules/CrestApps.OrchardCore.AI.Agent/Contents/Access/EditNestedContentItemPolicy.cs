using System.Text.Json.Nodes;
using System.Text.Json.Settings;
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
/// Checks what changing an item nested in a content item needs on that content item: the permission to edit, and the one to
/// publish unless the change is saved as a draft. When the content type of the nested item is securable, the
/// permission on the nested item is needed too, as in the content item's editor: to edit it, or to remove it. The items
/// nested in the payload, and the stored ones the call removes, are checked too. The content item is checked with the content
/// the call brings in as well, so Liquid in it needs the permission to manage Liquid templates.
/// </summary>
internal sealed class EditNestedContentItemPolicy : NestedContentItemsPolicy
{
    // The tool replaces the lists of a nested item too.
    private static readonly JsonMergeSettings _replaceArrays = new()
    {
        MergeArrayHandling = MergeArrayHandling.Replace,
    };

    /// <summary>
    /// Initializes a new instance of the <see cref="EditNestedContentItemPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    /// <param name="schemaDefinitions">The schemas of the content parts and fields.</param>
    public EditNestedContentItemPolicy(
        IAuthorizationService authorizationService,
        IContentManager contentManager,
        IContentDefinitionManager contentDefinitionManager,
        IEnumerable<IContentSchemaDefinition> schemaDefinitions)
        : base(authorizationService, contentManager, contentDefinitionManager, schemaDefinitions)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => CommonPermissions.EditContent;

    /// <inheritdoc/>
    protected override async Task<bool> IsAuthorizedAsync(AIToolAccessContext context, ContentItem record)
    {
        return await AuthorizationService.AuthorizeAsync(context.User, CommonPermissions.EditContent, record) &&
            (context.Arguments.GetFirstValueOrDefault("isDraft", true) || await AuthorizationService.AuthorizeAsync(context.User, CommonPermissions.PublishContent, record)) &&
            await MayChangeTheNestedItemAsync(context, record) &&
            await MayHoldTheChangeAsync(context, record);
    }

    // The content of the call, with the items nested in it at any depth.
    private async Task<bool> MayHoldTheChangeAsync(AIToolAccessContext context, ContentItem record)
    {
        if (context.ToolName != SaveNestedContentItemTool.TheName ||
            !AgentToolArguments.TryReadJsonObject(context.Arguments, "contentItem", out var payload) ||
            payload is null)
        {
            return true;
        }

        if (!await ContentItemEditAuthorization.MayHoldAsync(context.Services, context.User, record, payload, context.Arguments.GetFirstValueOrDefault("isDraft", true)))
        {
            return false;
        }

        JsonObject before = null;
        var after = payload;

        if (context.Arguments.TryGetFirstString("nestedContentItemId", out var nestedContentItemId))
        {
            var root = NestedContentItemTree.ToJson(context.Services, record);

            before = NestedContentItemTree.Find(await NestedContentItemTree.GetEntriesAsync(ContentDefinitionManager, root), nestedContentItemId)?.Item;

            // The tool says that there is no such nested item, and changes nothing.
            if (before is null)
            {
                return true;
            }

            after = before.DeepClone().AsObject();
            after.Merge(payload, _replaceArrays);
        }

        return await ContentItemEditAuthorization.MayChangeNestedItemsAsync(context.Services, context.User, before, after);
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        var refusal = base.GetRefusal(context);

        return context.Arguments.TryGetFirstString("contentItemId", out _)
            ? $"{refusal} The user must also be allowed to edit the nested item and each item nested in it that the call saves, or to create it when it is new, and to delete each stored one the call removes: an item missing from a list that is sent, or sent without its ContentItemId, is removed."
            : refusal;
    }

    // The nested item the call names, or the new one it adds, as the tools find it.
    private async Task<bool> MayChangeTheNestedItemAsync(AIToolAccessContext context, ContentItem record)
    {
        var root = NestedContentItemTree.ToJson(context.Services, record);
        var entries = await NestedContentItemTree.GetEntriesAsync(ContentDefinitionManager, root);

        // The remove tool reads no contentItem, so one that is sent anyway must not decide anything here.
        if (context.ToolName == RemoveNestedContentItemTool.TheName)
        {
            // The tool says that there is no such nested item, and changes nothing.
            return !context.Arguments.TryGetFirstString("nestedContentItemId", out var removedContentItemId) ||
                NestedContentItemTree.Find(entries, removedContentItemId) is not { } removed ||
                (await MayEditWithHoldersAsync(context, entries, removed.Container.Owner) && await MayRemoveNestedItemAsync(context, removed.Item));
        }

        // The tool refuses a contentItem that is not a JSON object, and changes nothing.
        if (!AgentToolArguments.TryReadJsonObject(context.Arguments, "contentItem", out var payload))
        {
            return true;
        }

        // The nested item that takes the item, when the call adds it to one or moves it there.
        if (context.Arguments.TryGetFirstString("parentNestedContentItemId", out var parentNestedContentItemId) &&
            NestedContentItemTree.Find(entries, parentNestedContentItemId) is { } parent &&
            !await MayEditWithHoldersAsync(context, entries, parent.Item))
        {
            return false;
        }

        if (context.Arguments.TryGetFirstString("nestedContentItemId", out var nestedContentItemId))
        {
            var entry = NestedContentItemTree.Find(entries, nestedContentItemId);

            // The tool says that there is no such nested item, and changes nothing.
            if (entry is null)
            {
                return true;
            }

            return await MayEditWithHoldersAsync(context, entries, entry.Item) &&
                (payload is null || await MaySaveNestedItemsAsync(context, record, entry.Item, payload));
        }

        // The tool asks for what is missing, and changes nothing.
        if (payload is null)
        {
            return true;
        }

        // A new nested item belongs to the caller, as a new content item does.
        foreach (var contentType in GetStrings(payload, nameof(ContentItem.ContentType)))
        {
            if (!await IsNestedItemAuthorizedAsync(context, CommonPermissions.EditContent, await CreateNewItemAsync(context, contentType.Trim())))
            {
                return false;
            }
        }

        return await MaySaveNestedItemsAsync(context, record, null, payload);
    }

    // A change inside a nested item changes that item, and every nested item that holds it. The content editor leaves all of
    // a nested item the user may not edit as it is, too.
    private async Task<bool> MayEditWithHoldersAsync(AIToolAccessContext context, List<NestedContentItemEntry> entries, JsonObject item)
    {
        while (entries.FirstOrDefault(entry => ReferenceEquals(entry.Item, item)) is { } entry)
        {
            if (!await IsNestedItemAuthorizedAsync(context, CommonPermissions.EditContent, NestedContentItemTree.ToContentItem(context.Services, entry.Item)))
            {
                return false;
            }

            item = entry.Container.Owner;
        }

        return true;
    }
}
