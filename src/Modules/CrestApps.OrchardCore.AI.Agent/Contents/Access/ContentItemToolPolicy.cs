using System.Security.Claims;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;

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
}
