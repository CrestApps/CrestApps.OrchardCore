using System.Net;
using System.Security.Claims;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.ThemeDesigner.Storage;
using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Renders a page of this site by requesting it with the signed-in designer's own cookies, so the page is rendered
/// exactly as they see it: with the profile they preview, their permissions and their theme.
/// </summary>
internal sealed partial class ThemePagePreviewer : IThemePagePreviewer
{
    /// <summary>
    /// The name of the HTTP client the previews are requested with.
    /// </summary>
    public const string HttpClientName = "ThemeDesignerPagePreview";

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ThemeProfileStore _store;

    public ThemePagePreviewer(
        IHttpContextAccessor httpContextAccessor,
        IHttpClientFactory httpClientFactory,
        ThemeProfileStore store)
    {
        _httpContextAccessor = httpContextAccessor;
        _httpClientFactory = httpClientFactory;
        _store = store;
    }

    public async Task<ThemePagePreview> RenderAsync(string path, CancellationToken cancellationToken = default)
    {
        var httpContext = _httpContextAccessor.HttpContext;

        if (httpContext?.User.Identity?.IsAuthenticated != true || !IsLocalPath(path))
        {
            return null;
        }

        var request = httpContext.Request;
        var address = new Uri($"{request.Scheme}://{request.Host}{request.PathBase}{path}");

        if (!IsOnThisSite(address, request))
        {
            return null;
        }

        using var message = new HttpRequestMessage(HttpMethod.Get, address);

        // The page is rendered as the designer: their cookies carry who they are, and so which profile they see.
        var cookies = request.Headers[HeaderNames.Cookie];

        if (cookies.Count > 0)
        {
            message.Headers.TryAddWithoutValidation(HeaderNames.Cookie, cookies.ToString());
        }

        message.Headers.TryAddWithoutValidation(HeaderNames.Accept, "text/html");

        // The page comes back with marks that start with this id around what each template drew (see ThemeShapeMarkers).
        var traceId = Guid.NewGuid().ToString("N");
        message.Headers.TryAddWithoutValidation(ThemeShapeTrace.Header, traceId);

        var client = _httpClientFactory.CreateClient(HttpClientName);

        using var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

        var html = await response.Content.ReadAsStringAsync(cancellationToken);
        var state = await _store.GetStateAsync(httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier), cancellationToken);
        var previewed = await _store.FindAsync(state?.PreviewProfileId, cancellationToken);

        var preview = Parse(html, traceId);
        preview.Path = path;
        preview.StatusCode = (int)response.StatusCode;
        preview.RedirectedTo = response.Headers.Location?.ToString();
        preview.Profile = previewed?.Name ?? (await _store.GetPublishedAsync(cancellationToken)).ProfileName;
        preview.IsPreview = previewed is not null;

        preview.StylesheetSizes = await MeasureStylesheetsAsync(client, request, cookies.ToString(), preview.Stylesheets, cancellationToken);

        if (preview.StatusCode >= 500)
        {
            preview.Error = ExtractError(ThemeShapeMarkers.Read(html, traceId).Html) ?? response.ReasonPhrase;
        }

        return preview;
    }

    public async Task<int?> GetStatusAsync(string address, CancellationToken cancellationToken = default)
    {
        var httpContext = _httpContextAccessor.HttpContext;

        if (httpContext?.User.Identity?.IsAuthenticated != true || !IsLocalPath(address))
        {
            return null;
        }

        var request = httpContext.Request;
        var target = new Uri($"{request.Scheme}://{request.Host}{address}");

        if (!IsOnThisSite(target, request))
        {
            return null;
        }

        using var message = new HttpRequestMessage(HttpMethod.Get, target);

        if (request.Headers[HeaderNames.Cookie] is { Count: > 0 } cookies)
        {
            message.Headers.TryAddWithoutValidation(HeaderNames.Cookie, cookies.ToString());
        }

        try
        {
            using var response = await _httpClientFactory.CreateClient(HttpClientName).SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

            return (int)response.StatusCode;
        }
        catch (HttpRequestException)
        {
            return null;
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    // Without the prefix the address is another site's, which doesn't get this user's cookies. The address is read after its
    // dot segments are gone, so /shop/../other is the other site's too.
    internal static bool IsOnThisSite(Uri address, HttpRequest request)
        => PathString.FromUriComponent(address).StartsWithSegments(request.PathBase);

    // The most stylesheets measured for one page.
    private const int MaxMeasuredStylesheets = 12;

    private static async Task<IReadOnlyList<ThemePageStylesheet>> MeasureStylesheetsAsync(
        HttpClient client,
        HttpRequest request,
        string cookies,
        IReadOnlyList<string> stylesheets,
        CancellationToken cancellationToken)
    {
        var sizes = new List<ThemePageStylesheet>();

        foreach (var url in stylesheets.Take(MaxMeasuredStylesheets))
        {
            var stylesheet = new ThemePageStylesheet
            {
                Url = url,
                IsSiteResource = url.Contains("/" + SiteResources.SiteResourcesConstants.RoutePrefix + "/", StringComparison.OrdinalIgnoreCase) ||
                    url.Contains("/" + ThemeDesignerConstants.PreviewResourcesRoutePrefix + "/", StringComparison.OrdinalIgnoreCase) ||
                    url.Contains("/" + ThemeDesignerConstants.PublishedResourcesRoutePrefix + "/", StringComparison.OrdinalIgnoreCase),
            };

            // Only this site's stylesheets are measured; a CDN's or another site's is never requested.
            if (IsLocalPath(url))
            {
                try
                {
                    var path = url.StartsWith(request.PathBase.Value ?? string.Empty, StringComparison.OrdinalIgnoreCase) && request.PathBase.HasValue
                        ? url[request.PathBase.Value.Length..]
                        : url;

                    using var message = new HttpRequestMessage(HttpMethod.Get, new Uri($"{request.Scheme}://{request.Host}{request.PathBase}{path}"));

                    if (!string.IsNullOrEmpty(cookies))
                    {
                        message.Headers.TryAddWithoutValidation(HeaderNames.Cookie, cookies);
                    }

                    using var response = await client.SendAsync(message, HttpCompletionOption.ResponseContentRead, cancellationToken);

                    if (response.IsSuccessStatusCode)
                    {
                        stylesheet.Bytes = (await response.Content.ReadAsByteArrayAsync(cancellationToken)).LongLength;
                    }
                }
                catch (HttpRequestException)
                {
                    // The size is left out; the preview itself still stands.
                }
            }

            sizes.Add(stylesheet);
        }

        return sizes;
    }

    /// <summary>
    /// Gets whether <paramref name="path"/> is a path on this site, and not an address of another site.
    /// </summary>
    /// <param name="path">The path to check.</param>
    internal static bool IsLocalPath(string path)
        => !string.IsNullOrEmpty(path) &&
            path[0] == '/' &&
            (path.Length == 1 || (path[1] != '/' && path[1] != '\\')) &&
            !path.Contains("://", StringComparison.Ordinal);

    /// <summary>
    /// Reads the title, the stylesheets, the scripts, the templates and a compact copy of the body of a page.
    /// </summary>
    /// <param name="html">The page's HTML.</param>
    /// <param name="traceId">The id the marks of the templates start with, or <see langword="null"/> without them.</param>
    internal static ThemePagePreview Parse(string html, string traceId = null)
    {
        var page = ThemeShapeMarkers.Read(html, traceId);

        html = page.Html;

        var preview = new ThemePagePreview
        {
            Title = Text(TitlePattern().Match(html).Groups[1].Value),
            Stylesheets = StylesheetPattern().Matches(html)
                .Select(match => HrefPattern().Match(match.Value).Groups[1].Value)
                .Where(href => !string.IsNullOrEmpty(href))
                .Select(WebUtility.HtmlDecode)
                .ToArray(),
            Scripts = ScriptSourcePattern().Matches(html)
                .Select(match => WebUtility.HtmlDecode(match.Groups[1].Value))
                .ToArray(),
            RenderedTemplates = page.Templates,
        };

        var body = BodyPattern().Match(page.Marked);
        var markup = body.Success ? body.Groups[1].Value : page.Marked;

        markup = PreviewBarPattern().Replace(markup, string.Empty);
        markup = ScriptBlockPattern().Replace(markup, string.Empty);
        markup = StyleBlockPattern().Replace(markup, string.Empty);
        markup = CommentPattern().Replace(markup, string.Empty);
        markup = SvgPattern().Replace(markup, "<svg/>");
        markup = WhiteSpacePattern().Replace(markup, " ").Trim();

        // Taking something out can make a comment of what was around it, which must not pass for a mark.
        markup = markup.Replace("<!--", "&lt;!--", StringComparison.Ordinal);

        preview.BodyMarkup = ThemeShapeMarkers.WriteBody(body.Success ? page.Marked[..body.Groups[1].Index] : string.Empty, markup, page.Templates);

        return preview;
    }

    // The developer exception page names the error in its title block; other error pages in their first heading.
    private static string ExtractError(string html)
    {
        var match = ErrorTitlePattern().Match(html);

        if (!match.Success)
        {
            match = HeadingPattern().Match(html);
        }

        return match.Success ? Text(match.Groups[1].Value) : null;
    }

    private static string Text(string html)
        => WebUtility.HtmlDecode(WhiteSpacePattern().Replace(TagPattern().Replace(html ?? string.Empty, " "), " ")).Trim();

    [GeneratedRegex(@"<title[^>]*>(.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex TitlePattern();

    [GeneratedRegex(@"<link\b[^>]*\brel\s*=\s*[""']?stylesheet[""']?[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex StylesheetPattern();

    [GeneratedRegex(@"\bhref\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase)]
    private static partial Regex HrefPattern();

    [GeneratedRegex(@"<script\b[^>]*\bsrc\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase)]
    private static partial Regex ScriptSourcePattern();

    [GeneratedRegex(@"<body[^>]*>(.*)</body>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex BodyPattern();

    [GeneratedRegex(@"<div[^>]*data-appearance-preview-bar.*?</form>\s*</div>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex PreviewBarPattern();

    [GeneratedRegex(@"<script\b.*?</script>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex ScriptBlockPattern();

    [GeneratedRegex(@"<style\b.*?</style>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex StyleBlockPattern();

    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex CommentPattern();

    [GeneratedRegex(@"<svg\b.*?</svg>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex SvgPattern();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhiteSpacePattern();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex TagPattern();

    [GeneratedRegex(@"<div class=""titleerror"">(.*?)</div>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex ErrorTitlePattern();

    [GeneratedRegex(@"<h[12][^>]*>(.*?)</h[12]>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex HeadingPattern();
}
