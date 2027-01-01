using System.Security.Claims;
using CrestApps.OrchardCore.ThemeDesigner.Storage;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.Environment.Cache;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Works out, once per request, which profile the page is rendered with.
/// </summary>
internal sealed class ThemeProfileContext : IThemeProfileContext
{
    /// <summary>
    /// The tag of every cached part of a page, removed when the site shows another profile.
    /// </summary>
    public const string PublishedCacheTag = "theme-profile-published";

    private const string UsersArea = "OrchardCore.Users";

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ThemeProfileStore _store;
    private readonly ThemeDesignAccess _access;
    private readonly ThemePublishedProfileMonitor _monitor;
    private readonly ITagCache _tagCache;
    private readonly AdminOptions _adminOptions;

    private Task<ActiveThemeProfile> _active;

    public ThemeProfileContext(
        IHttpContextAccessor httpContextAccessor,
        ThemeProfileStore store,
        ThemeDesignAccess access,
        ThemePublishedProfileMonitor monitor,
        ITagCache tagCache,
        IOptions<AdminOptions> adminOptions)
    {
        _httpContextAccessor = httpContextAccessor;
        _store = store;
        _access = access;
        _monitor = monitor;
        _tagCache = tagCache;
        _adminOptions = adminOptions.Value;
    }

    /// <summary>
    /// Gets the profile the page is rendered with. The Theme Designer's own pages always have the published one, and show
    /// nothing it adds to the admin, so a profile that breaks the admin can still be corrected or taken down there.
    /// </summary>
    public Task<ActiveThemeProfile> GetActiveAsync(CancellationToken cancellationToken = default)
        => _active ??= ResolveAsync();

    private async Task<ActiveThemeProfile> ResolveAsync()
    {
        var published = await _store.GetPublishedAsync();

        // The request that publishes leaves it to the next one, because others still cache what was published before.
        if (!_store.HasChangedPublished && _monitor.HasChanged(published.VersionId))
        {
            await _tagCache.RemoveTagAsync(PublishedCacheTag);
        }

        if (await GetPreviewAsync() is { } preview)
        {
            return preview;
        }

        if (string.IsNullOrEmpty(published.ProfileId))
        {
            return null;
        }

        var httpContext = _httpContextAccessor.HttpContext;
        var isSignIn = httpContext is not null && IsSignInToThemeDesigner(httpContext);

        return new ActiveThemeProfile
        {
            ProfileId = published.ProfileId,
            Name = published.ProfileName,
            Content = isSignIn ? ThemeProfileContent.Empty : published.Content,
            LeavesAdminAlone = isSignIn || (httpContext is not null && IsThemeDesignerPage(httpContext)),
        };
    }

    private async Task<ActiveThemeProfile> GetPreviewAsync()
    {
        var httpContext = _httpContextAccessor.HttpContext;

        if (httpContext?.User.Identity?.IsAuthenticated != true || IsThemeDesignerPage(httpContext))
        {
            return null;
        }

        // Someone who may no longer change the site's look doesn't see what isn't published either. Asked first, so the pages
        // of everyone else don't read what designers are doing.
        if (!await _access.CanDesignAsync() ||
            await _store.GetStateAsync(httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier)) is not { PreviewProfileId: { Length: > 0 } } state ||
            await _store.FindAsync(state.PreviewProfileId) is not { } profile)
        {
            return null;
        }

        return new ActiveThemeProfile
        {
            ProfileId = profile.ProfileId,
            Name = profile.Name,
            Content = new ThemeProfileContent(profile.Items),
            IsPreview = true,
        };
    }

    // Someone who is signed out gets to the profiles through the sign-in page, which a profile can hide too. On the way there it
    // shows the theme as it came. The sign-in page of everyone else keeps the site's look.
    private bool IsSignInToThemeDesigner(HttpContext httpContext)
    {
        if (!string.Equals(httpContext.GetRouteValue("area") as string, UsersArea, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var returnUrl = httpContext.Request.Query["returnUrl"].ToString();
        var profiles = $"{httpContext.Request.PathBase}/{_adminOptions.AdminUrlPrefix}/appearance-and-styling";

        return returnUrl.StartsWith(profiles, StringComparison.OrdinalIgnoreCase) &&
            (returnUrl.Length == profiles.Length || returnUrl[profiles.Length] is '/' or '?');
    }

    private static bool IsThemeDesignerPage(HttpContext httpContext)
        => string.Equals(httpContext.GetRouteValue("area") as string, ThemeDesignerFeatures.ThemeDesigner, StringComparison.OrdinalIgnoreCase);
}
