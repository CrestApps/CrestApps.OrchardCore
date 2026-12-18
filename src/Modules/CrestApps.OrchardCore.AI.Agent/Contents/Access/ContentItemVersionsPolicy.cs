using System.Security.Claims;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;

namespace CrestApps.OrchardCore.AI.Agent.Contents.Access;

/// <summary>
/// The base of the policies of the tools that read the version history of a content item. The permission is checked on its
/// current version.
/// </summary>
internal abstract class ContentItemVersionsPolicy : AIToolRecordPolicy<ContentItemVersions>
{
    private readonly IContentManager _contentManager;
    private readonly IContentDefinitionManager _contentDefinitionManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="ContentItemVersionsPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    protected ContentItemVersionsPolicy(
        IAuthorizationService authorizationService,
        IContentManager contentManager,
        IContentDefinitionManager contentDefinitionManager)
        : base(authorizationService)
    {
        _contentManager = contentManager;
        _contentDefinitionManager = contentDefinitionManager;
    }

    /// <inheritdoc/>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return await AuthorizationService.AuthorizeContentTypeDefinitionsAsync(user, Permission, await _contentDefinitionManager.ListTypeDefinitionsAsync(), _contentManager);
    }

    /// <inheritdoc/>
    protected override async ValueTask<ContentItemVersions> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        if (!context.Arguments.TryGetFirstString("contentItemId", out var contentItemId))
        {
            return null;
        }

        // Each version is its own document; a higher document ID is a newer version.
        var versions = (await _contentManager.GetAllVersionsAsync(contentItemId.Trim()))
            .OrderByDescending(version => version.Id)
            .ToList();

        if (versions.Count == 0)
        {
            return null;
        }

        var current = versions.FirstOrDefault(version => version.Latest)
            ?? versions.FirstOrDefault(version => version.Published)
            ?? versions[0];

        return new ContentItemVersions(current, versions);
    }

    /// <inheritdoc/>
    protected override Task<bool> IsAuthorizedAsync(AIToolAccessContext context, ContentItemVersions record)
    {
        return AuthorizationService.AuthorizeAsync(context.User, Permission, record.Current);
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return context.Arguments.TryGetFirstString("contentItemId", out var contentItemId)
            ? $"The user has no content item with the ID '{contentItemId}' whose versions they may see. Use listContentItems to find the right one."
            : "The contentItemId argument is required.";
    }
}
