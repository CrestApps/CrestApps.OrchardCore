using System.Security.Claims;
using CrestApps.OrchardCore.ThemeDesigner.Storage;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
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

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ThemeProfileStore _store;
    private readonly ThemeDesignAccess _access;
    private readonly ThemePublishedProfileMonitor _monitor;
    private readonly ITagCache _tagCache;

    private Task<ActiveThemeProfile> _active;

    public ThemeProfileContext(
        IHttpContextAccessor httpContextAccessor,
        ThemeProfileStore store,
        ThemeDesignAccess access,
        ThemePublishedProfileMonitor monitor,
        ITagCache tagCache)
    {
        _httpContextAccessor = httpContextAccessor;
        _store = store;
        _access = access;
        _monitor = monitor;
        _tagCache = tagCache;
    }

    /// <summary>
    /// Gets the profile the page is rendered with. The Theme Designer's own pages always show the published one, so a
    /// profile that breaks the admin can still be corrected there.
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

        return string.IsNullOrEmpty(published.ProfileId)
            ? null
            : new ActiveThemeProfile
            {
                ProfileId = published.ProfileId,
                Name = published.ProfileName,
                Content = published.Content,
            };
    }

    private async Task<ActiveThemeProfile> GetPreviewAsync()
    {
        var httpContext = _httpContextAccessor.HttpContext;

        if (httpContext?.User.Identity?.IsAuthenticated != true || IsThemeDesignerPage(httpContext))
        {
            return null;
        }

        var state = await _store.GetStateAsync(httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier));

        // Someone who may no longer change the site's look doesn't see what isn't published either.
        if (string.IsNullOrEmpty(state?.PreviewProfileId) ||
            !await _access.CanDesignAsync() ||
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

    private static bool IsThemeDesignerPage(HttpContext httpContext)
        => string.Equals(httpContext.GetRouteValue("area") as string, ThemeDesignerFeatures.ThemeDesigner, StringComparison.OrdinalIgnoreCase);
}
