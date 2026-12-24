namespace CrestApps.OrchardCore.Seo.Audits;

/// <summary>
/// What an anonymous visitor, or a crawler, gets for a page: the response and the facts read from its HTML.
/// </summary>
public sealed class SeoPage
{
    /// <summary>
    /// Gets or sets the absolute URL that was fetched.
    /// </summary>
    public string Url { get; set; }

    /// <summary>
    /// Gets or sets the HTTP status code of the response.
    /// </summary>
    public int StatusCode { get; set; }

    /// <summary>
    /// Gets or sets the URL the response came from after redirects.
    /// </summary>
    public string FinalUrl { get; set; }

    /// <summary>
    /// Gets or sets how long the response took, in milliseconds.
    /// </summary>
    public long ResponseMilliseconds { get; set; }

    /// <summary>
    /// Gets or sets the response headers that matter to crawlers, such as <c>X-Robots-Tag</c> and <c>Link</c>.
    /// </summary>
    public IDictionary<string, string> Headers { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or sets the size of the HTML, in bytes.
    /// </summary>
    public long HtmlBytes { get; set; }

    /// <summary>
    /// Gets or sets the language of the <c>html</c> element.
    /// </summary>
    public string Language { get; set; }

    /// <summary>
    /// Gets or sets the text of the <c>title</c> element.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets the meta description.
    /// </summary>
    public string MetaDescription { get; set; }

    /// <summary>
    /// Gets or sets the meta robots directives.
    /// </summary>
    public string MetaRobots { get; set; }

    /// <summary>
    /// Gets or sets the canonical URL, as written.
    /// </summary>
    public string Canonical { get; set; }

    /// <summary>
    /// Gets or sets the content of the viewport meta element.
    /// </summary>
    public string Viewport { get; set; }

    /// <summary>
    /// Gets or sets the Open Graph and Twitter card properties, such as <c>og:title</c>.
    /// </summary>
    public IDictionary<string, string> SocialTags { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or sets the alternate links, such as the Markdown version and the other languages.
    /// </summary>
    public IList<SeoPageAlternate> Alternates { get; set; } = [];

    /// <summary>
    /// Gets or sets the headings of the main content, in order.
    /// </summary>
    public IList<SeoPageHeading> Headings { get; set; } = [];

    /// <summary>
    /// Gets or sets the blocks of the main content, in order: paragraphs, list items, table cells and quotes.
    /// </summary>
    public IList<SeoPageBlock> Blocks { get; set; } = [];

    /// <summary>
    /// Gets or sets the links in the page.
    /// </summary>
    public IList<SeoPageLink> Links { get; set; } = [];

    /// <summary>
    /// Gets or sets the images of the main content.
    /// </summary>
    public IList<SeoPageImage> Images { get; set; } = [];

    /// <summary>
    /// Gets or sets the number of lists in the main content.
    /// </summary>
    public int ListCount { get; set; }

    /// <summary>
    /// Gets or sets the number of tables in the main content.
    /// </summary>
    public int TableCount { get; set; }

    /// <summary>
    /// Gets or sets the JSON-LD scripts, as written.
    /// </summary>
    public IList<string> JsonLd { get; set; } = [];

    /// <summary>
    /// Gets or sets the URLs of resources loaded over plain HTTP by a page served over HTTPS.
    /// </summary>
    public IList<string> InsecureResources { get; set; } = [];

    /// <summary>
    /// Gets or sets the text of the main content.
    /// </summary>
    public string Text { get; set; }

    /// <summary>
    /// Gets or sets the Markdown of the main content.
    /// </summary>
    public string Markdown { get; set; }
}

/// <summary>
/// A heading of a page.
/// </summary>
/// <param name="Level">The level, from 1 to 6.</param>
/// <param name="Text">The text.</param>
public sealed record SeoPageHeading(int Level, string Text);

/// <summary>
/// A block of text of a page.
/// </summary>
/// <param name="Kind">The element, such as <c>p</c>, <c>li</c>, <c>td</c> or <c>blockquote</c>.</param>
/// <param name="Text">The text.</param>
/// <param name="HeadingIndex">The index of the heading the block follows, or -1 before the first heading.</param>
public sealed record SeoPageBlock(string Kind, string Text, int HeadingIndex);

/// <summary>
/// A link of a page.
/// </summary>
/// <param name="Href">The <c>href</c>, as written.</param>
/// <param name="Url">The absolute URL, or <see langword="null"/> when it is no web URL.</param>
/// <param name="Text">The text, or the <c>alt</c> of its image, or its <c>aria-label</c>.</param>
/// <param name="Rel">The <c>rel</c>.</param>
/// <param name="Internal">Whether it points to the same site.</param>
/// <param name="InMainContent">Whether it is in the main content rather than the menus or footer.</param>
public sealed record SeoPageLink(string Href, string Url, string Text, string Rel, bool Internal, bool InMainContent);

/// <summary>
/// An image of a page.
/// </summary>
/// <param name="Source">The URL.</param>
/// <param name="Alt">The <c>alt</c>, or <see langword="null"/> when it has none.</param>
/// <param name="Decorative">Whether it is marked decorative (an empty <c>alt</c> or <c>role="presentation"</c>).</param>
public sealed record SeoPageImage(string Source, string Alt, bool Decorative);

/// <summary>
/// An alternate link of a page.
/// </summary>
/// <param name="Href">The URL.</param>
/// <param name="Type">The media type, such as <c>text/markdown</c>.</param>
/// <param name="Language">The <c>hreflang</c>.</param>
public sealed record SeoPageAlternate(string Href, string Type, string Language);
