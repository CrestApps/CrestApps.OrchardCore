using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ContentAccessControl.AI.Access;

/// <summary>
/// Checks the permission to edit the content item a call names, as its editor does. Publishing new roles also needs the
/// permission to publish it. Both can be granted for one content type or for the caller's own items.
/// </summary>
internal sealed class ContentItemAccessRolesPolicy : AIToolRecordPolicy<ContentItem>
{
    private readonly IContentManager _contentManager;
    private readonly IContentDefinitionManager _contentDefinitionManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="ContentItemAccessRolesPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    public ContentItemAccessRolesPolicy(
        IAuthorizationService authorizationService,
        IContentManager contentManager,
        IContentDefinitionManager contentDefinitionManager)
        : base(authorizationService)
    {
        _contentManager = contentManager;
        _contentDefinitionManager = contentDefinitionManager;
    }

    /// <inheritdoc/>
    public override Permission Permission => CommonPermissions.EditContent;

    /// <summary>
    /// Determines whether a user may pick the tool: they may edit content items of at least one type, or their own.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return await AuthorizationService.AuthorizeContentTypeDefinitionsAsync(user, Permission, await _contentDefinitionManager.ListTypeDefinitionsAsync(), _contentManager);
    }

    /// <inheritdoc/>
    protected override async ValueTask<ContentItem> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        return ReadContentItemId(context) is { } contentItemId
            ? await _contentManager.GetAsync(contentItemId, VersionOptions.Latest)
            : null;
    }

    /// <inheritdoc/>
    protected override async Task<bool> IsAuthorizedAsync(AIToolAccessContext context, ContentItem record)
    {
        if (!await base.IsAuthorizedAsync(context, record))
        {
            return false;
        }

        if (!MayPublish(context))
        {
            return true;
        }

        // The tool publishes the new roles of an item that has a published version, and keeps any other in its draft.
        var hasPublishedVersion = record.Published ||
            await _contentManager.GetAsync(record.ContentItemId, VersionOptions.Published) is not null;

        return !hasPublishedVersion || await AuthorizationService.AuthorizeAsync(context.User, CommonPermissions.PublishContent, record);
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        if (ReadContentItemId(context) is not { } contentItemId)
        {
            return "The contentItemId argument is required.";
        }

        return MayPublish(context)
            ? $"The current user may not change and publish the roles of a content item with the ID '{contentItemId}'. Pass saveAsDraft: true to save the roles in a draft, or use listContentItems to find the right item."
            : $"The current user may not edit a content item with the ID '{contentItemId}'. Use listContentItems to find the right one.";
    }

    private static bool MayPublish(AIToolAccessContext context)
    {
        return context.ToolName == SetContentItemAccessRolesTool.TheName &&
            ContentAccessControlAIToolBase.ReadBool(context.Arguments, "saveAsDraft") != true;
    }

    private static string ReadContentItemId(AIToolAccessContext context)
    {
        return ContentAccessControlAIToolBase.ReadString(context.Arguments, "contentItemId");
    }
}
