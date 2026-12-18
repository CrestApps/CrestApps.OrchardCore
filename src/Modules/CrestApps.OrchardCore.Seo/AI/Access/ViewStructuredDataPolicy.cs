using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Seo.AI.Access;

/// <summary>
/// Checks the permission to view on the published version of the content item a call names, as its page on the site does.
/// An item that is not published is checked on its latest version, because the tool says that it has no page.
/// </summary>
internal sealed class ViewStructuredDataPolicy : AIToolRecordPolicy<ContentItem>
{
    private readonly IContentManager _contentManager;
    private readonly IContentDefinitionManager _contentDefinitionManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="ViewStructuredDataPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    public ViewStructuredDataPolicy(
        IAuthorizationService authorizationService,
        IContentManager contentManager,
        IContentDefinitionManager contentDefinitionManager)
        : base(authorizationService)
    {
        _contentManager = contentManager;
        _contentDefinitionManager = contentDefinitionManager;
    }

    /// <inheritdoc/>
    public override Permission Permission => CommonPermissions.ViewContent;

    /// <summary>
    /// Determines whether a user may pick the tool: they may view content items of at least one type, or their own.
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
        if (ReadContentItemId(context) is not { } contentItemId)
        {
            return null;
        }

        return await _contentManager.GetAsync(contentItemId, VersionOptions.Published)
            ?? await _contentManager.GetAsync(contentItemId, VersionOptions.Latest);
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return ReadContentItemId(context) is { } contentItemId
            ? $"The current user may not view a content item with the ID '{contentItemId}'. Use listContentItems to find the right one."
            : "The contentItemId argument is required.";
    }

    private static string ReadContentItemId(AIToolAccessContext context)
    {
        var contentItemId = context.Arguments.TryGetValue("contentItemId", out var value)
            ? GetContentItemStructuredDataTool.ReadText(value)
            : null;

        return string.IsNullOrEmpty(contentItemId) ? null : contentItemId;
    }
}
