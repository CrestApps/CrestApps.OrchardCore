using System.Security.Claims;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.Contents.Access;

/// <summary>
/// The base of the policies of the tools that read a menu or a taxonomy by its ID, alias or title, or list all of them.
/// It hands the tool the version the caller may see: the latest one, which can be a draft, to those who may edit the item,
/// and the published one, which is what the site shows, to everyone else.
/// </summary>
internal abstract class ViewNamedContentItemPolicy : AIToolRecordPolicy<ViewableContentItems>
{
    private readonly IContentManager _contentManager;
    private readonly IContentDefinitionManager _contentDefinitionManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="ViewNamedContentItemPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    protected ViewNamedContentItemPolicy(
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
    /// Gets the technical name of the content type a title is looked up in.
    /// </summary>
    protected abstract string ContentType { get; }

    /// <summary>
    /// Gets the name of the argument that names the content item.
    /// </summary>
    protected abstract string ArgumentName { get; }

    /// <summary>
    /// Gets the permission of the item's own editor. Those who hold it may see the drafts, as those who may edit the
    /// content item do.
    /// </summary>
    protected abstract Permission EditorPermission { get; }

    /// <inheritdoc/>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return await AuthorizationService.AuthorizeContentTypeDefinitionsAsync(user, Permission, await _contentDefinitionManager.ListTypeDefinitionsAsync(), _contentManager);
    }

    /// <inheritdoc/>
    protected sealed override async ValueTask<ViewableContentItems> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        if (context.Arguments.TryGetFirstString(ArgumentName, out var name))
        {
            var contentItem = await FindViewableAsync(context, name.Trim());

            return contentItem is null
                ? null
                : new ViewableContentItems([contentItem]);
        }

        // Without a name the tool lists all of them, so viewing some content types is not enough.
        return await AuthorizationService.AuthorizeAsync(context.User, Permission)
            ? new ViewableContentItems(await ListViewableAsync(context))
            : null;
    }

    /// <inheritdoc/>
    protected sealed override Task<bool> IsAuthorizedAsync(AIToolAccessContext context, ViewableContentItems record)
    {
        // The permission was checked on each item to pick its version, and an item the caller may not see is not in the record.
        return Task.FromResult(true);
    }

    private async Task<ContentItem> FindViewableAsync(AIToolAccessContext context, string name)
    {
        var contentItem = await ContentItemLookup.FindLatestAsync(context.Services, name);

        if (contentItem is not null)
        {
            return await GetViewableVersionAsync(context.User, contentItem);
        }

        // The title is compared with the one the caller may see, so a draft's new title can't be guessed.
        var matches = (await ListViewableAsync(context))
            .Where(candidate => string.Equals(candidate.DisplayText?.Trim(), name, StringComparison.OrdinalIgnoreCase))
            .ToList();

        return matches.Count == 1
            ? matches[0]
            : null;
    }

    private async Task<List<ContentItem>> ListViewableAsync(AIToolAccessContext context)
    {
        var contentItems = new List<ContentItem>();

        foreach (var latest in await ContentItemLookup.ListLatestAsync(context.Services, ContentType))
        {
            if (await GetViewableVersionAsync(context.User, latest) is { } contentItem)
            {
                contentItems.Add(contentItem);
            }
        }

        return contentItems;
    }

    private async Task<ContentItem> GetViewableVersionAsync(ClaimsPrincipal user, ContentItem latest)
    {
        var contentItem = latest.Published || await MayEditAsync(user, latest)
            ? latest
            : await _contentManager.GetAsync(latest.ContentItemId, VersionOptions.Published);

        return contentItem is not null && await AuthorizationService.AuthorizeAsync(user, Permission, contentItem)
            ? contentItem
            : null;
    }

    private async Task<bool> MayEditAsync(ClaimsPrincipal user, ContentItem contentItem)
    {
        return await AuthorizationService.AuthorizeAsync(user, CommonPermissions.EditContent, contentItem) ||
            await AuthorizationService.AuthorizeAsync(user, EditorPermission);
    }
}
