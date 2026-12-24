using System.Security.Claims;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.Contents.Access;

/// <summary>
/// The base of the policies that check a permission on the content item a call names. It loads the version the tool works
/// on and hands it to the tool.
/// </summary>
internal abstract class ContentItemToolPolicy : AIToolRecordPolicy<ContentItem>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ContentItemToolPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    protected ContentItemToolPolicy(
        IAuthorizationService authorizationService,
        IContentManager contentManager,
        IContentDefinitionManager contentDefinitionManager)
        : base(authorizationService)
    {
        ContentManager = contentManager;
        ContentDefinitionManager = contentDefinitionManager;
    }

    /// <summary>
    /// Gets the content manager.
    /// </summary>
    protected IContentManager ContentManager { get; }

    /// <summary>
    /// Gets the content definition manager.
    /// </summary>
    protected IContentDefinitionManager ContentDefinitionManager { get; }

    /// <summary>
    /// Gets the version of the content item the tool works on. The default is the latest one.
    /// </summary>
    protected virtual VersionOptions Version => VersionOptions.Latest;

    /// <summary>
    /// Determines whether a user may pick the tool. Content permissions are also granted for one content type or for the
    /// user's own content, so holding one of those is enough.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return await AuthorizationService.AuthorizeContentTypeDefinitionsAsync(user, Permission, await ContentDefinitionManager.ListTypeDefinitionsAsync(), ContentManager);
    }

    /// <inheritdoc/>
    protected override async ValueTask<ContentItem> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        return context.Arguments.TryGetFirstString("contentItemId", out var contentItemId)
            ? await ContentManager.GetAsync(contentItemId.Trim(), Version)
            : null;
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return context.Arguments.TryGetFirstString("contentItemId", out var contentItemId)
            ? $"The user has no content item with the ID '{contentItemId}' that they may do this with. Use listContentItems to find the right one."
            : "The contentItemId argument is required.";
    }

    /// <summary>
    /// Creates the item to check for a new one, as the Create page does: an item of the content type owned by the caller,
    /// which has no content item ID yet.
    /// </summary>
    /// <param name="context">The call.</param>
    /// <param name="contentType">The name of the content type.</param>
    /// <returns>The content item, or <see langword="null"/> when there is no such content type.</returns>
    protected async Task<ContentItem> CreateNewItemAsync(AIToolAccessContext context, string contentType)
    {
        var definition = string.IsNullOrEmpty(contentType)
            ? null
            : await ContentDefinitionManager.GetTypeDefinitionAsync(contentType);

        return definition is null
            ? null
            : new ContentItem
            {
                ContentType = definition.Name,
                Owner = context.User.FindFirstValue(ClaimTypes.NameIdentifier),
            };
    }

    /// <summary>
    /// Determines whether the caller may do something with an item nested in another one, as the editor of that item does:
    /// the permission on the nested item is needed only when its content type is securable.
    /// </summary>
    /// <param name="context">The call.</param>
    /// <param name="permission">The permission.</param>
    /// <param name="nestedItem">The nested item, or <see langword="null"/> for a new one of a content type that does not exist, which the tools refuse.</param>
    /// <returns><see langword="true"/> when the caller may do it.</returns>
    protected async Task<bool> IsNestedItemAuthorizedAsync(AIToolAccessContext context, Permission permission, ContentItem nestedItem)
    {
        var definition = string.IsNullOrEmpty(nestedItem?.ContentType)
            ? null
            : await ContentDefinitionManager.GetTypeDefinitionAsync(nestedItem.ContentType);

        return definition is null || !definition.IsSecurable() || await AuthorizationService.AuthorizeAsync(context.User, permission, nestedItem);
    }
}
