using System.Security.Claims;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Mcp.Handlers;

/// <summary>
/// Checks what the caller of an MCP request may read. The permission of the MCP resource only says who may ask for it: the
/// content item or the file a request names is checked here, for the same caller.
/// </summary>
internal static class McpResourceCaller
{
    /// <summary>
    /// The permission Orchard Core's Secure Media feature checks before it serves a file. It is found by name, because it
    /// only exists while that feature is on.
    /// </summary>
    public const string ViewMediaPermissionName = "ViewMediaContent";

    /// <summary>
    /// Gets the caller, as the access gate sees them.
    /// </summary>
    /// <param name="services">The services of the request.</param>
    /// <returns>The caller; a principal that is not signed in when there is nobody.</returns>
    public static ClaimsPrincipal Get(IServiceProvider services)
    {
        return AIToolCallerPrincipal.Get(services) ?? new ClaimsPrincipal(new ClaimsIdentity());
    }

    /// <summary>
    /// Determines whether the caller may read this version of a content item: the published version with the permission to
    /// view it, a draft or an old version only when the caller may also preview or edit the item.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="caller">The caller.</param>
    /// <param name="contentItem">The version of the content item.</param>
    /// <returns><see langword="true"/> when the caller may read it.</returns>
    public static async Task<bool> MayReadAsync(IAuthorizationService authorizationService, ClaimsPrincipal caller, ContentItem contentItem)
    {
        if (!await authorizationService.AuthorizeAsync(caller, CommonPermissions.ViewContent, contentItem))
        {
            return false;
        }

        return contentItem.Published ||
            await authorizationService.AuthorizeAsync(caller, CommonPermissions.PreviewContent, contentItem) ||
            await authorizationService.AuthorizeAsync(caller, CommonPermissions.EditContent, contentItem);
    }

    /// <summary>
    /// Determines whether the caller may read a file of the media library, as Secure Media decides it for the file's
    /// address: its folder's permission, the content item of an attached media field, the owner of a user's folder.
    /// </summary>
    /// <remarks>
    /// While Secure Media is off the permission does not exist, and Orchard Core serves every file of the media library to
    /// anyone who has its address. The file is then not kept from the caller here either.
    /// </remarks>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="permissionService">The permission service.</param>
    /// <param name="caller">The caller.</param>
    /// <param name="path">The path of the file in the media library.</param>
    /// <returns><see langword="true"/> when the caller may read it.</returns>
    public static async Task<bool> MayReadMediaAsync(
        IAuthorizationService authorizationService,
        IPermissionService permissionService,
        ClaimsPrincipal caller,
        string path)
    {
        var permission = await permissionService.FindByNameAsync(ViewMediaPermissionName);

        // The path must be passed as an object: a text would name an authorization policy.
        return permission is null || await authorizationService.AuthorizeAsync(caller, permission, (object)path);
    }
}
