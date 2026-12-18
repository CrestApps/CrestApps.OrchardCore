using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.Seo.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Net.Http.Headers;
using OrchardCore.ContentLocalization.Models;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Routing;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Seo.Markdown;

/// <summary>
/// Serves the Markdown version of a public page: at the page's path with <c>.md</c> added (<c>/index.md</c> for the
/// home page), and at the page's own path to a request that asks for <c>text/markdown</c>.
/// </summary>
internal sealed class MarkdownPageMiddleware
{
    /// <summary>
    /// The media type of Markdown.
    /// </summary>
    public const string MarkdownMediaType = "text/markdown";

    private readonly RequestDelegate _next;
    private readonly ILogger<MarkdownPageMiddleware> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="MarkdownPageMiddleware"/> class.
    /// </summary>
    /// <param name="next">The next middleware.</param>
    /// <param name="logger">The logger, for pages whose Markdown could not be written.</param>
    public MarkdownPageMiddleware(RequestDelegate next, ILogger<MarkdownPageMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    /// <summary>
    /// Serves the Markdown version of the requested page, or passes the request on.
    /// </summary>
    /// <param name="httpContext">The HTTP context.</param>
    /// <param name="siteService">The site service.</param>
    /// <param name="autorouteEntries">The Autoroute entries, which map paths to content items.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="visibility">The rule that decides which items are public pages.</param>
    /// <param name="renderer">The Markdown renderer.</param>
    /// <returns>A task that completes when the response is written or the next middleware is done.</returns>
    public async Task InvokeAsync(
        HttpContext httpContext,
        ISiteService siteService,
        IAutorouteEntries autorouteEntries,
        IContentManager contentManager,
        ISeoContentVisibility visibility,
        IContentMarkdownRenderer renderer)
    {
        var request = httpContext.Request;

        if (!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method))
        {
            await _next(httpContext);

            return;
        }

        var path = request.Path.Value;
        string pagePath;

        if (MarkdownPageUrls.TryGetPagePath(path, out var markdownPagePath))
        {
            pagePath = markdownPagePath;
        }
        else if (AcceptsMarkdown(request))
        {
            pagePath = path;
        }
        else
        {
            await _next(httpContext);

            return;
        }

        var settings = await siteService.GetSettingsAsync<LlmsTxtSettings>();

        if (!settings.MarkdownPagesEnabled)
        {
            await _next(httpContext);

            return;
        }

        var contentItemId = await FindContentItemIdAsync(pagePath, siteService, autorouteEntries);
        var contentItem = string.IsNullOrEmpty(contentItemId)
            ? null
            : await contentManager.GetAsync(contentItemId, VersionOptions.Published);

        var result = contentItem is null
            ? null
            : await visibility.GetVisibilityAsync(contentItem);

        if (result is null || !result.IsVisible)
        {
            // A path that is not a public page is the application's to answer, such as a real file named *.md.
            await _next(httpContext);

            return;
        }

        string markdown;

        try
        {
            markdown = await renderer.RenderAsync(contentItem, httpContext.RequestAborted);
        }
        catch (Exception ex) when (markdownPagePath is null && !ex.IsFatal() && ex is not OperationCanceledException)
        {
            // An agent that asked for Markdown in the Accept header still gets the page as HTML.
            _logger.LogError(ex, "The Markdown version of the content item '{ContentItemId}' could not be written.", contentItem.ContentItemId);

            await _next(httpContext);

            return;
        }

        var body = WriteFrontMatter(contentItem, result) + (markdown ?? string.Empty).Trim() + "\n";
        var etag = $"\"{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(body)))[..16]}\"";
        var response = httpContext.Response;

        response.Headers.Vary = HeaderNames.Accept;
        response.Headers.ETag = etag;
        // A .md URL holds only Markdown, so any cache may keep it. Markdown sent at the page's own URL, because the
        // request accepted it, stays out of shared caches that might ignore Vary and hand it to browsers.
        response.Headers.CacheControl = markdownPagePath is null ? "private, max-age=300" : "public, max-age=300";
        response.Headers.Link = $"<{result.Url}>; rel=\"canonical\"";

        // The Markdown copy must not compete with the page in search results.
        response.Headers["X-Robots-Tag"] = "noindex";

        if (contentItem.ModifiedUtc is { } modified)
        {
            response.Headers.LastModified = DateTime.SpecifyKind(modified, DateTimeKind.Utc).ToString("R", CultureInfo.InvariantCulture);
        }

        if (request.Headers.IfNoneMatch.Any(value => value == etag))
        {
            response.StatusCode = StatusCodes.Status304NotModified;

            return;
        }

        response.ContentType = MarkdownMediaType + "; charset=utf-8";

        if (HttpMethods.IsHead(request.Method))
        {
            return;
        }

        await response.WriteAsync(body, httpContext.RequestAborted);
    }

    /// <summary>
    /// Decides whether a request asks for Markdown rather than HTML: it accepts <c>text/markdown</c> with a quality at
    /// least that of <c>text/html</c>.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns><see langword="true"/> when the request prefers Markdown.</returns>
    internal static bool AcceptsMarkdown(HttpRequest request)
    {
        var accept = request.GetTypedHeaders().Accept;

        if (accept is null || accept.Count == 0)
        {
            return false;
        }

        double? markdown = null;
        double html = 0;

        foreach (var value in accept)
        {
            var quality = value.Quality ?? 1;

            if (value.MediaType.Equals(MarkdownMediaType, StringComparison.OrdinalIgnoreCase))
            {
                markdown = Math.Max(markdown ?? 0, quality);
            }
            else if (value.MediaType.Equals("text/html", StringComparison.OrdinalIgnoreCase))
            {
                html = Math.Max(html, quality);
            }
        }

        return markdown is > 0 && markdown >= html;
    }

    /// <summary>
    /// Writes the YAML front matter of a page's Markdown version. Dates are machine values in UTC.
    /// </summary>
    /// <param name="contentItem">The content item.</param>
    /// <param name="visibility">The page's URL, title and description.</param>
    /// <returns>The front matter, ending with a blank line.</returns>
    internal static string WriteFrontMatter(ContentItem contentItem, SeoContentVisibilityResult visibility)
    {
        var builder = new StringBuilder();

        builder.Append("---").Append('\n');
        AppendValue(builder, "title", visibility.Title);
        AppendValue(builder, "url", visibility.Url);
        AppendValue(builder, "description", visibility.Description);

        if (contentItem.TryGet<LocalizationPart>(out var localization))
        {
            AppendValue(builder, "language", localization.Culture);
        }

        AppendValue(builder, "type", contentItem.ContentType);

        if (contentItem.PublishedUtc is { } published)
        {
            AppendValue(builder, "published", DateTime.SpecifyKind(published, DateTimeKind.Utc).ToString("O", CultureInfo.InvariantCulture));
        }

        if (contentItem.ModifiedUtc is { } modified)
        {
            AppendValue(builder, "modified", DateTime.SpecifyKind(modified, DateTimeKind.Utc).ToString("O", CultureInfo.InvariantCulture));
        }

        builder.Append("---").Append('\n');
        builder.Append('\n');

        return builder.ToString();
    }

    private static void AppendValue(StringBuilder builder, string name, string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        // A double-quoted YAML scalar on one line, so no value can end the front matter or inject keys.
        var escaped = value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal)
            .Replace("\r", " ", StringComparison.Ordinal)
            .Replace("\n", " ", StringComparison.Ordinal)
            .Trim();

        builder.Append(name).Append(": \"").Append(escaped).Append("\"\n");
    }

    private static async Task<string> FindContentItemIdAsync(string pagePath, ISiteService siteService, IAutorouteEntries autorouteEntries)
    {
        if (string.IsNullOrEmpty(pagePath) || pagePath == "/")
        {
            var site = await siteService.GetSiteSettingsAsync();

            return site.HomeRoute is not null &&
                site.HomeRoute.TryGetValue("contentItemId", out var homeId)
                ? homeId?.ToString()
                : null;
        }

        var (found, entry) = await autorouteEntries.TryGetEntryByPathAsync(pagePath);

        // A contained item (a JSON path into another item) has no Markdown version of its own.
        return found && string.IsNullOrEmpty(entry.JsonPath)
            ? entry.ContentItemId
            : null;
    }
}
