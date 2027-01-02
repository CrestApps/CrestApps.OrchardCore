using System.Security.Claims;
using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.SiteResources.Services;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using CrestApps.OrchardCore.ThemeDesigner.Storage;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.ThemeDesigner.Endpoints;

/// <summary>
/// Serves the stylesheets and scripts of profiles: the published one's to everyone, and a previewed one's to the
/// designer who previews it.
/// </summary>
internal static class ProfileResourceEndpoints
{
    public static async Task<IResult> GetPublishedAsync(
        string fileName,
        HttpContext httpContext,
        ThemeProfileStore store,
        IAuthorizationService authorizationService)
    {
        if (Find(fileName, (await store.GetPublishedAsync()).Content) is not { Enabled: true } resource)
        {
            return Results.NotFound();
        }

        var adminOnly = resource.Target == SiteResourceTarget.Admin;

        if (adminOnly && !await authorizationService.AuthorizeAsync(httpContext.User, AdminPermissions.AccessAdminPanel))
        {
            return Results.NotFound();
        }

        return SiteResourceResponses.Serve(httpContext, resource, httpContext.Request.Query["v"], isPrivate: adminOnly);
    }

    public static async Task<IResult> GetPreviewAsync(
        string fileName,
        HttpContext httpContext,
        ThemeProfileStore store,
        ThemeDesignAccess access)
    {
        if (httpContext.User.Identity?.IsAuthenticated != true || !await access.CanDesignAsync())
        {
            return Results.NotFound();
        }

        var state = await store.GetStateAsync(httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier));
        var profile = await store.FindAsync(state?.PreviewProfileId);

        return profile is not null && Find(fileName, new ThemeProfileContent(profile.Items)) is { } resource
            ? SiteResourceResponses.Serve(httpContext, resource, httpContext.Request.Query["v"], isPrivate: true)
            : Results.NotFound();
    }

    private static SiteResource Find(string fileName, ThemeProfileContent content)
        => SiteResourceResponses.TryParseFileName(fileName, out var name, out var type) &&
            content.FindResource(name) is { Hidden: false, Resource: { } resource } &&
            resource.Type == type
                ? resource
                : null;
}
