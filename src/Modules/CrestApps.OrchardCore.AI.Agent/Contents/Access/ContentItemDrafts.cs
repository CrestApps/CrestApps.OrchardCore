using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;

namespace CrestApps.OrchardCore.AI.Agent.Contents.Access;

/// <summary>
/// Decides who may see a version of a content item that the site does not show: a draft or an earlier version.
/// </summary>
internal static class ContentItemDrafts
{
    /// <summary>
    /// Determines whether a user may see the unpublished versions of a content item, its title included. As in Orchard
    /// Core, the permission to preview or to edit the item is needed; the one to view it covers only the published version.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="user">The user.</param>
    /// <param name="contentItem">The content item.</param>
    /// <returns><see langword="true"/> when the user may see them.</returns>
    public static async Task<bool> MaySeeAsync(IAuthorizationService authorizationService, ClaimsPrincipal user, ContentItem contentItem)
    {
        ArgumentNullException.ThrowIfNull(authorizationService);
        ArgumentNullException.ThrowIfNull(contentItem);

        return await authorizationService.AuthorizeAsync(user, CommonPermissions.PreviewContent, contentItem) ||
            await authorizationService.AuthorizeAsync(user, CommonPermissions.EditContent, contentItem);
    }
}
