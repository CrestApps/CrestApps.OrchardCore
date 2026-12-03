using System.Security.Claims;
using CrestApps.OrchardCore.ContentTransfer.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Entities;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.ContentTransfer.BackgroundTasks;

/// <summary>
/// Checks the uploader of an import as the uploader's own request would be checked: when
/// <see cref="ContentImportOptions.RequireEditPermissionPerItem"/> is on (the default), that the uploader may change each
/// existing item a row names; and, when the import publishes, that the uploader may publish what it saves.
/// </summary>
internal static class ImportItemAuthorization
{
    /// <summary>
    /// Whether a user may publish a new item of a content type that the user owns, which is how Orchard Core checks the
    /// publish button of a new item.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="user">The user.</param>
    /// <param name="contentType">The content type.</param>
    /// <param name="userId">The id of the user, who owns the new item.</param>
    public static Task<bool> MayPublishTypeAsync(IAuthorizationService authorizationService, ClaimsPrincipal user, string contentType, string userId)
        => authorizationService.AuthorizeAsync(user, CommonPermissions.PublishContent, new ContentItem { ContentType = contentType, Owner = userId });

    /// <summary>
    /// Builds the publish check for an import (review 4: new rows were published with no <c>PublishContent</c> check,
    /// and <c>PublishImportedContent</c> comes from the upload form).
    /// </summary>
    /// <param name="services">The services of the scope.</param>
    /// <param name="entry">The import.</param>
    /// <param name="options">The import options.</param>
    /// <returns>
    /// The check, or <see langword="null"/> when the import does not publish. With
    /// <see cref="ContentImportOptions.RequireEditPermissionPerItem"/> on, each item is checked as it will be saved;
    /// otherwise each content type is checked once, as a new item of that type the uploader owns. When the uploader no
    /// longer exists, nothing may be published.
    /// </returns>
    public static async Task<Func<ContentItem, Task<bool>>> CreatePublishCheckAsync(IServiceProvider services, ContentTransferEntry entry, ContentImportOptions options)
    {
        if (!entry.GetOrCreate<ImportContentOptionsPart>().PublishImportedContent)
        {
            return null;
        }

        var principal = await CreatePrincipalAsync(services, entry.Owner);

        if (principal is null)
        {
            return _ => Task.FromResult(false);
        }

        var authorizationService = services.GetRequiredService<IAuthorizationService>();

        if (options?.RequireEditPermissionPerItem != false)
        {
            return contentItem => authorizationService.AuthorizeAsync(principal, CommonPermissions.PublishContent, contentItem);
        }

        var byType = new Dictionary<string, bool>(StringComparer.Ordinal);

        return async contentItem =>
        {
            // An item that isn't the uploader's, someone else's or one with no owner (made by a recipe, say), is checked as it
            // is: asked as a new item of the uploader's own, publishing it would pass for an uploader who may publish only
            // their own content. A new row always is the uploader's, as its owner is set before this check.
            if (!string.Equals(contentItem.Owner, entry.Owner, StringComparison.Ordinal))
            {
                return await authorizationService.AuthorizeAsync(principal, CommonPermissions.PublishContent, contentItem);
            }

            if (!byType.TryGetValue(contentItem.ContentType, out var allowed))
            {
                allowed = await MayPublishTypeAsync(authorizationService, principal, contentItem.ContentType, entry.Owner);
                byType[contentItem.ContentType] = allowed;
            }

            return allowed;
        };
    }

    /// <summary>
    /// Builds the check for an import.
    /// </summary>
    /// <param name="services">The services of the scope.</param>
    /// <param name="entry">The import.</param>
    /// <param name="options">The import options.</param>
    /// <returns>
    /// The check, or <see langword="null"/> when items aren't checked one by one. When the uploader no longer exists,
    /// every existing item is refused.
    /// </returns>
    public static async Task<Func<ContentItem, Task<bool>>> CreateAsync(IServiceProvider services, ContentTransferEntry entry, ContentImportOptions options)
    {
        // Options that weren't bound check each item, as the option's default does.
        if (options?.RequireEditPermissionPerItem == false)
        {
            return null;
        }

        var principal = await CreatePrincipalAsync(services, entry.Owner);

        if (principal is null)
        {
            return _ => Task.FromResult(false);
        }

        var authorizationService = services.GetRequiredService<IAuthorizationService>();
        var publishes = entry.GetOrCreate<ImportContentOptionsPart>().PublishImportedContent;

        return async contentItem =>
            await authorizationService.AuthorizeAsync(principal, CommonPermissions.EditContent, contentItem) &&
            (!publishes || await authorizationService.AuthorizeAsync(principal, CommonPermissions.PublishContent, contentItem));
    }

    private static async Task<ClaimsPrincipal> CreatePrincipalAsync(IServiceProvider services, string userId)
    {
        if (string.IsNullOrEmpty(userId) ||
            services.GetService<UserManager<IUser>>() is not { } users ||
            services.GetService<IUserClaimsPrincipalFactory<IUser>>() is not { } principals ||
            await users.FindByIdAsync(userId) is not { } user)
        {
            return null;
        }

        return await principals.CreateAsync(user);
    }
}
