using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Seo.Services;

/// <summary>
/// Builds the absolute URL of the site and of a content item's page.
/// </summary>
internal sealed class ContentItemUrlResolver
{
    private readonly IContentManager _contentManager;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly LinkGenerator _linkGenerator;
    private readonly ISiteService _siteService;
    private readonly ShellSettings _shellSettings;

    /// <summary>
    /// Initializes a new instance of the <see cref="ContentItemUrlResolver"/> class.
    /// </summary>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="linkGenerator">The link generator, which builds the URL of a content item.</param>
    /// <param name="siteService">The site service, which gives the site's base URL.</param>
    /// <param name="shellSettings">The tenant's settings, which give its URL prefix.</param>
    public ContentItemUrlResolver(
        IContentManager contentManager,
        IHttpContextAccessor httpContextAccessor,
        LinkGenerator linkGenerator,
        ISiteService siteService,
        ShellSettings shellSettings)
    {
        _contentManager = contentManager;
        _httpContextAccessor = httpContextAccessor;
        _linkGenerator = linkGenerator;
        _siteService = siteService;
        _shellSettings = shellSettings;
    }

    /// <summary>
    /// Gets the absolute URL of the site, without a trailing slash: the base URL of the site settings, or the URL of the
    /// current request.
    /// </summary>
    /// <returns>The URL, or an empty string when neither is known.</returns>
    public async Task<string> GetBaseUrlAsync()
    {
        var site = await _siteService.GetSiteSettingsAsync();

        if (!string.IsNullOrWhiteSpace(site.BaseUrl))
        {
            return site.BaseUrl.TrimEnd('/');
        }

        var request = _httpContextAccessor.HttpContext?.Request;

        if (request is null)
        {
            return string.Empty;
        }

        return $"{request.Scheme}://{request.Host}{request.PathBase}";
    }

    /// <summary>
    /// Gets the path of a content item's page, relative to the host and including the tenant's path base.
    /// </summary>
    /// <param name="contentItem">The content item.</param>
    /// <returns>The path, or <see langword="null"/> when the content item has no page.</returns>
    public async Task<string> GetPathAsync(ContentItem contentItem)
    {
        var metadata = await _contentManager.PopulateAspectAsync<ContentItemMetadata>(contentItem);

        if (metadata.DisplayRouteValues is null)
        {
            return null;
        }

        var httpContext = _httpContextAccessor.HttpContext;

        if (httpContext is not null)
        {
            return _linkGenerator.GetPathByRouteValues(httpContext, routeName: null, metadata.DisplayRouteValues);
        }

        // Without a request, such as in a background task, the link generator knows nothing of the tenant's URL prefix.
        // Autoroute only maps an item to its own URL when the address carries ambient values, which come from the
        // request; empty ones keep it from falling back to /Contents/ContentItems/{id}.
        var address = new RouteValuesAddress
        {
            ExplicitValues = new RouteValueDictionary(metadata.DisplayRouteValues),
            AmbientValues = [],
        };

        var path = _linkGenerator.GetPathByAddress(address, new RouteValueDictionary(metadata.DisplayRouteValues));

        return path is null || string.IsNullOrEmpty(_shellSettings.RequestUrlPrefix)
            ? path
            : $"/{_shellSettings.RequestUrlPrefix}{path}";
    }

    /// <summary>
    /// Builds the absolute URL of a content item's page.
    /// </summary>
    /// <param name="contentItem">The content item.</param>
    /// <returns>The URL, or <see langword="null"/> when the content item has no page.</returns>
    public async Task<string> GetUrlAsync(ContentItem contentItem)
    {
        var path = await GetPathAsync(contentItem);

        if (path is null)
        {
            return null;
        }

        return ToAbsoluteUrl(await GetBaseUrlAsync(), path);
    }

    /// <summary>
    /// Turns a path of the site into an absolute URL. The path from the link generator already includes the tenant's
    /// path base, so only the scheme and host of the base URL are used for it.
    /// </summary>
    /// <param name="baseUrl">The absolute URL of the site.</param>
    /// <param name="path">The path, which starts with a slash, or an absolute URL.</param>
    /// <returns>The absolute URL.</returns>
    internal static string ToAbsoluteUrl(string baseUrl, string path)
    {
        if (string.IsNullOrEmpty(path) ||
            Uri.TryCreate(path, UriKind.Absolute, out var absolute) && (absolute.Scheme == Uri.UriSchemeHttp || absolute.Scheme == Uri.UriSchemeHttps))
        {
            return path;
        }

        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var site))
        {
            return path;
        }

        if (!path.StartsWith('/'))
        {
            path = "/" + path;
        }

        return $"{site.Scheme}://{site.Authority}{path}";
    }

    /// <summary>
    /// Builds the absolute URL of a content item's page.
    /// </summary>
    /// <param name="contentItem">The content item.</param>
    /// <param name="context">The structured data context, which knows the site's URL.</param>
    /// <returns>The URL, or <see langword="null"/> when the content item has no page.</returns>
    public async Task<string> GetUrlAsync(ContentItem contentItem, StructuredDataContext context)
    {
        var path = await GetPathAsync(contentItem);

        return path is null
            ? null
            : context.ToAbsoluteUrl(path);
    }
}
