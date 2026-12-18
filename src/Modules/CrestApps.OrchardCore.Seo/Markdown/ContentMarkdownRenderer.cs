using System.Security.Claims;
using System.Text.Encodings.Web;
using CrestApps.Core.DataIngestion;
using CrestApps.OrchardCore.Seo.Services;
using Microsoft.AspNetCore.Http;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;

namespace CrestApps.OrchardCore.Seo.Markdown;

/// <summary>
/// Writes a content item's main content as Markdown: the first <see cref="IContentMarkdownProvider"/> that knows the
/// item writes it, otherwise the item's rendered <c>Detail</c> display (without the layout, menus or footer) is
/// converted from HTML.
/// </summary>
internal sealed class ContentMarkdownRenderer : IContentMarkdownRenderer
{
    private static readonly string[] _navigationSelectors = ["nav", "[role=navigation]"];

    private static readonly Endpoint _renderingEndpoint = new(null, EndpointMetadataCollection.Empty, "Advanced SEO Markdown");

    private readonly IEnumerable<IContentMarkdownProvider> _providers;
    private readonly IContentItemDisplayManager _contentItemDisplayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;
    private readonly IDisplayHelper _displayHelper;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IHtmlToMarkdownConverter _converter;
    private readonly ContentItemUrlResolver _urlResolver;
    private readonly HtmlEncoder _htmlEncoder;

    /// <summary>
    /// Initializes a new instance of the <see cref="ContentMarkdownRenderer"/> class.
    /// </summary>
    /// <param name="providers">The Markdown providers.</param>
    /// <param name="contentItemDisplayManager">The content item display manager, which builds the item's display.</param>
    /// <param name="updateModelAccessor">The update model accessor the display manager needs.</param>
    /// <param name="displayHelper">The display helper, which renders the display to HTML.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor; the display can only be rendered in a request.</param>
    /// <param name="converter">The HTML to Markdown converter.</param>
    /// <param name="urlResolver">The resolver of the site's URL, which makes links absolute.</param>
    /// <param name="htmlEncoder">The HTML encoder.</param>
    public ContentMarkdownRenderer(
        IEnumerable<IContentMarkdownProvider> providers,
        IContentItemDisplayManager contentItemDisplayManager,
        IUpdateModelAccessor updateModelAccessor,
        IDisplayHelper displayHelper,
        IHttpContextAccessor httpContextAccessor,
        IHtmlToMarkdownConverter converter,
        ContentItemUrlResolver urlResolver,
        HtmlEncoder htmlEncoder)
    {
        _providers = providers;
        _contentItemDisplayManager = contentItemDisplayManager;
        _updateModelAccessor = updateModelAccessor;
        _displayHelper = displayHelper;
        _httpContextAccessor = httpContextAccessor;
        _converter = converter;
        _urlResolver = urlResolver;
        _htmlEncoder = htmlEncoder;
    }

    /// <inheritdoc/>
    public async Task<string> RenderAsync(ContentItem contentItem, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(contentItem);

        foreach (var provider in _providers.OrderBy(provider => provider.Order))
        {
            var markdown = await provider.GetMarkdownAsync(contentItem, cancellationToken);

            if (!string.IsNullOrWhiteSpace(markdown))
            {
                return markdown.Trim();
            }
        }

        // Shapes render only in a request; a background caller reads the page over HTTP instead.
        if (_httpContextAccessor.HttpContext is null)
        {
            return null;
        }

        var httpContext = _httpContextAccessor.HttpContext;

        // A request that matched no endpoint, such as /index.md or /llms-full.txt, would make templates that build
        // URLs (Url.Action, for example) look for the old IRouter and throw; with an endpoint they use the link
        // generator, as they do on the page itself.
        var endpoint = httpContext.GetEndpoint();

        if (endpoint is null)
        {
            httpContext.SetEndpoint(_renderingEndpoint);
        }

        // The Markdown is what any visitor reads, and it is cached and shared: render it as an anonymous visitor, so
        // what the display shows only to the signed-in user (edit links, items they may see) never ends up in it.
        var user = httpContext.User;
        httpContext.User = new ClaimsPrincipal(new ClaimsIdentity());

        try
        {
            var shape = await _contentItemDisplayManager.BuildDisplayAsync(contentItem, _updateModelAccessor.ModelUpdater, "Detail");
            var content = await _displayHelper.ShapeExecuteAsync(shape);

            await using var writer = new StringWriter();
            content.WriteTo(writer, _htmlEncoder);

            return ConvertHtml(writer.ToString(), await _urlResolver.GetBaseUrlAsync());
        }
        finally
        {
            httpContext.User = user;

            if (endpoint is null)
            {
                httpContext.SetEndpoint(null);
            }
        }
    }

    /// <summary>
    /// Converts the HTML of a page or of a display to Markdown, with links made absolute.
    /// </summary>
    /// <param name="html">The HTML.</param>
    /// <param name="baseUrl">The absolute URL relative links are resolved against.</param>
    /// <returns>The Markdown, or <see langword="null"/> when there is no text.</returns>
    public string ConvertHtml(string html, string baseUrl)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return null;
        }

        var markdown = _converter.Convert(html, new HtmlToMarkdownOptions
        {
            BaseUri = Uri.TryCreate(baseUrl + "/", UriKind.Absolute, out var baseUri)
                ? baseUri
                : null,

            // Some themes render the site's menu in the content's own template; it is not the page's content.
            RemoveSelectors = _navigationSelectors,
        });

        return string.IsNullOrWhiteSpace(markdown)
            ? null
            : markdown.Trim();
    }
}
