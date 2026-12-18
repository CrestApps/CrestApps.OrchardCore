using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using CrestApps.Core.Support;
using CrestApps.Core.DataIngestion;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Seo.Audits;

/// <summary>
/// Fetches a page of the tenant the way an anonymous crawler does, and reads the facts the checks need from its HTML.
/// It only fetches URLs on the tenant's own host, so an audit can never be pointed at another server.
/// </summary>
internal sealed partial class SeoPageReader
{
    /// <summary>
    /// The name of the HTTP client the reader uses.
    /// </summary>
    public const string HttpClientName = "CrestApps.Seo.Audit";

    /// <summary>
    /// The largest page the reader reads, in bytes.
    /// </summary>
    internal const int MaxBytes = 5 * 1024 * 1024;

    private const int MaxRedirects = 5;

    private const string BlockSelector = "h1,h2,h3,h4,h5,h6,p,li,td,th,blockquote,dd,dt,pre";

    private static readonly string[] _keptHeaders = ["X-Robots-Tag", "Link", "Content-Type", "Cache-Control", "Last-Modified", "Vary"];

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IHtmlToMarkdownConverter _converter;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SeoPageReader"/> class.
    /// </summary>
    /// <param name="httpClientFactory">The HTTP client factory.</param>
    /// <param name="converter">The HTML to Markdown converter.</param>
    /// <param name="logger">The logger.</param>
    public SeoPageReader(
        IHttpClientFactory httpClientFactory,
        IHtmlToMarkdownConverter converter,
        ILogger<SeoPageReader> logger)
    {
        _httpClientFactory = httpClientFactory;
        _converter = converter;
        _logger = logger;
    }

    /// <summary>
    /// Fetches and reads a page.
    /// </summary>
    /// <param name="url">The absolute URL of the page.</param>
    /// <param name="baseUrl">The absolute URL of the tenant; the page must be on its host.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page; a page that could not be loaded has status 0.</returns>
    public async Task<SeoPage> ReadAsync(string url, string baseUrl, CancellationToken cancellationToken = default)
    {
        var page = new SeoPage { Url = url };

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            !Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri) ||
            !IsSameSite(uri, baseUri))
        {
            return page;
        }

        var client = _httpClientFactory.CreateClient(HttpClientName);
        var stopwatch = Stopwatch.StartNew();

        try
        {
            using var response = await SendAsync(client, uri, baseUri, cancellationToken);

            page.StatusCode = (int)response.StatusCode;
            page.FinalUrl = response.RequestMessage?.RequestUri?.ToString() ?? url;
            page.ResponseMilliseconds = stopwatch.ElapsedMilliseconds;

            foreach (var name in _keptHeaders)
            {
                if (response.Headers.TryGetValues(name, out var values) || response.Content.Headers.TryGetValues(name, out values))
                {
                    page.Headers[name] = string.Join(", ", values);
                }
            }

            var mediaType = response.Content.Headers.ContentType?.MediaType;

            if (mediaType is not null && !mediaType.Contains("html", StringComparison.OrdinalIgnoreCase))
            {
                return page;
            }

            var html = await ReadLimitedAsync(response.Content, cancellationToken);

            page.HtmlBytes = Encoding.UTF8.GetByteCount(html);

            Read(page, html, new Uri(page.FinalUrl), baseUri);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "The SEO audit could not load the page '{Url}'.", url.SanitizeLogValue());
            page.StatusCode = 0;
        }

        return page;
    }

    /// <summary>
    /// Reads the facts of a page from its HTML.
    /// </summary>
    /// <param name="page">The page to fill.</param>
    /// <param name="html">The HTML.</param>
    /// <param name="pageUri">The URL the HTML came from, which relative links are resolved against.</param>
    /// <param name="baseUri">The URL of the tenant, which decides which links are internal.</param>
    internal void Read(SeoPage page, string html, Uri pageUri, Uri baseUri)
    {
        var document = new HtmlParser().ParseDocument(html ?? string.Empty);
        var head = document.Head;

        page.Language = document.DocumentElement?.GetAttribute("lang");
        page.Title = Collapse(document.QuerySelector("title")?.TextContent);
        page.MetaDescription = GetMeta(document, "description");
        page.MetaRobots = GetMeta(document, "robots");
        page.Viewport = GetMeta(document, "viewport");
        page.Canonical = document.QuerySelector("link[rel~='canonical']")?.GetAttribute("href");

        foreach (var meta in document.QuerySelectorAll("meta[property], meta[name]"))
        {
            var name = meta.GetAttribute("property") ?? meta.GetAttribute("name");

            if (name is not null &&
                (name.StartsWith("og:", StringComparison.OrdinalIgnoreCase) || name.StartsWith("twitter:", StringComparison.OrdinalIgnoreCase)))
            {
                page.SocialTags.TryAdd(name, meta.GetAttribute("content"));
            }
        }

        foreach (var link in document.QuerySelectorAll("link[rel~='alternate']"))
        {
            page.Alternates.Add(new SeoPageAlternate(link.GetAttribute("href"), link.GetAttribute("type"), link.GetAttribute("hreflang")));
        }

        foreach (var script in document.QuerySelectorAll("script[type='application/ld+json']"))
        {
            page.JsonLd.Add(script.TextContent);
        }

        if (pageUri.Scheme == Uri.UriSchemeHttps)
        {
            foreach (var element in document.QuerySelectorAll("img[src], script[src], iframe[src], source[src], video[src], audio[src], link[rel~='stylesheet'][href]"))
            {
                var source = element.GetAttribute("src") ?? element.GetAttribute("href");

                if (source is not null && source.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                {
                    page.InsecureResources.Add(source);
                }
            }
        }

        var main = FindMain(document);
        var mainIsBody = main == document.Body;

        foreach (var link in document.QuerySelectorAll("a[href]"))
        {
            var href = link.GetAttribute("href");
            var absolute = ToWebUrl(pageUri, href);
            var text = Collapse(link.TextContent);

            if (string.IsNullOrEmpty(text))
            {
                text = link.GetAttribute("aria-label") ?? link.QuerySelector("img[alt]")?.GetAttribute("alt") ?? link.GetAttribute("title");
            }

            page.Links.Add(new SeoPageLink(
                href,
                absolute?.ToString(),
                text,
                link.GetAttribute("rel"),
                absolute is not null && string.Equals(absolute.Host, baseUri.Host, StringComparison.OrdinalIgnoreCase),
                main is not null && main.Contains(link) && !IsChrome(link, main, mainIsBody)));
        }

        if (main is null)
        {
            return;
        }

        foreach (var image in main.QuerySelectorAll("img"))
        {
            if (IsChrome(image, main, mainIsBody))
            {
                continue;
            }

            var alt = image.HasAttribute("alt") ? image.GetAttribute("alt") : null;
            var role = image.GetAttribute("role");
            var decorative = alt == string.Empty || role is "presentation" or "none" || image.GetAttribute("aria-hidden") == "true";

            page.Images.Add(new SeoPageImage(image.GetAttribute("src"), alt, decorative));
        }

        page.ListCount = main.QuerySelectorAll("ul, ol").Count(list => !IsChrome(list, main, mainIsBody));
        page.TableCount = main.QuerySelectorAll("table").Count(table => !IsChrome(table, main, mainIsBody));

        var headingIndex = -1;

        foreach (var element in main.QuerySelectorAll(BlockSelector))
        {
            if (IsChrome(element, main, mainIsBody) || element.Closest("script, style, noscript, template") is not null)
            {
                continue;
            }

            var tag = element.LocalName;

            if (tag.Length == 2 && tag[0] == 'h' && char.IsDigit(tag[1]))
            {
                var text = Collapse(element.TextContent);

                if (!string.IsNullOrEmpty(text))
                {
                    page.Headings.Add(new SeoPageHeading(tag[1] - '0', text));
                    headingIndex = page.Headings.Count - 1;
                }

                continue;
            }

            // A block that holds other blocks is counted through them, so no text is counted twice.
            if (element.QuerySelector(BlockSelector) is not null)
            {
                continue;
            }

            var blockText = Collapse(element.TextContent);

            if (!string.IsNullOrEmpty(blockText))
            {
                var kind = element.Closest("blockquote") is not null ? "blockquote" : tag;

                page.Blocks.Add(new SeoPageBlock(kind, blockText, headingIndex));
            }
        }

        // Some themes write the page's title outside the main element.
        if (!page.Headings.Any(heading => heading.Level == 1))
        {
            var title = document.QuerySelectorAll("h1").FirstOrDefault(heading => heading.Closest("nav, footer") is null);

            if (title is not null && !string.IsNullOrEmpty(Collapse(title.TextContent)))
            {
                page.Headings.Insert(0, new SeoPageHeading(1, Collapse(title.TextContent)));
                page.Blocks = page.Blocks.Select(block => block with { HeadingIndex = block.HeadingIndex + 1 }).ToList();
            }
        }

        page.Text = page.Blocks.Count > 0
            ? string.Join('\n', page.Blocks.Select(block => block.Text))
            : Collapse(main.TextContent);

        try
        {
            page.Markdown = _converter.Convert(main.OuterHtml, new HtmlToMarkdownOptions
            {
                BaseUri = pageUri,
                RemoveSelectors = mainIsBody ? ["header", "nav", "footer", "aside", "form", "script", "style", "noscript"] : ["nav", "form", "script", "style", "noscript"],
            });
        }
        catch (Exception ex) when (!ex.IsFatal())
        {
            _logger.LogWarning(ex, "The Markdown of the page '{Url}' could not be written.", pageUri.ToString().SanitizeLogValue());
        }
    }

    /// <summary>
    /// Finds the element that holds the page's main content: <c>main</c>, then <c>[role=main]</c>, then a single
    /// <c>article</c>, then the body.
    /// </summary>
    internal static IElement FindMain(IDocument document)
    {
        var main = document.QuerySelector("main") ?? document.QuerySelector("[role='main']");

        if (main is not null)
        {
            return main;
        }

        var articles = document.QuerySelectorAll("article");

        return articles.Length == 1 ? articles[0] : document.Body;
    }

    /// <summary>
    /// Decides whether an element is part of the site's menus, header or footer rather than the page's content.
    /// </summary>
    private static bool IsChrome(IElement element, IElement main, bool mainIsBody)
    {
        for (var current = element.ParentElement; current is not null && current != main.ParentElement; current = current.ParentElement)
        {
            if (current.LocalName is "nav" or "aside" || current.GetAttribute("role") is "navigation" or "banner" or "contentinfo")
            {
                return true;
            }

            if (mainIsBody && current.LocalName is "header" or "footer")
            {
                return true;
            }
        }

        return false;
    }

    private static string GetMeta(IDocument document, string name)
        => document.QuerySelectorAll("meta[name]")
            .FirstOrDefault(meta => string.Equals(meta.GetAttribute("name"), name, StringComparison.OrdinalIgnoreCase))
            ?.GetAttribute("content");

    private static Uri ToWebUrl(Uri pageUri, string href)
    {
        if (string.IsNullOrWhiteSpace(href) || href.StartsWith('#'))
        {
            return null;
        }

        return Uri.TryCreate(pageUri, href.Trim(), out var uri) && uri.Scheme is "http" or "https"
            ? uri
            : null;
    }

    private static string Collapse(string text)
        => string.IsNullOrWhiteSpace(text) ? null : SpacesPattern().Replace(text, " ").Trim();

    private static async Task<string> ReadLimitedAsync(HttpContent content, CancellationToken cancellationToken)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellationToken);
        using var memory = new MemoryStream();

        var buffer = new byte[81920];
        int read;

        while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            if (memory.Length + read > MaxBytes)
            {
                memory.Write(buffer, 0, (int)(MaxBytes - memory.Length));

                break;
            }

            memory.Write(buffer, 0, read);
        }

        var charset = content.Headers.ContentType?.CharSet;
        var encoding = Encoding.UTF8;

        if (!string.IsNullOrEmpty(charset))
        {
            try
            {
                encoding = Encoding.GetEncoding(charset.Trim('"'));
            }
            catch (ArgumentException)
            {
                // A charset the runtime does not know: read the page as UTF-8, as browsers fall back to.
            }
        }

        return encoding.GetString(memory.GetBuffer(), 0, (int)memory.Length);
    }

    /// <summary>
    /// Gets a page, following redirects only while they stay on the site's host: the client follows none itself, so
    /// a redirect rule can never make the audit fetch another or an internal host. A redirect elsewhere is returned
    /// as it is, and its status shows in the audit.
    /// </summary>
    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, Uri uri, Uri baseUri, CancellationToken cancellationToken)
    {
        var current = uri;

        for (var hop = 0; ; hop++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, current);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));

            var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            var status = (int)response.StatusCode;

            if (status is < 300 or > 399 || response.Headers.Location is not { } location || hop >= MaxRedirects)
            {
                return response;
            }

            var next = location.IsAbsoluteUri ? location : new Uri(current, location);

            if (!IsSameSite(next, baseUri))
            {
                return response;
            }

            response.Dispose();
            current = next;
        }
    }

    private static bool IsSameSite(Uri uri, Uri baseUri)
        => string.Equals(uri.Host, baseUri.Host, StringComparison.OrdinalIgnoreCase) && uri.Scheme is "http" or "https";

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex SpacesPattern();
}
