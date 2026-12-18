namespace CrestApps.OrchardCore.Seo.Models;

/// <summary>
/// The site settings of <c>llms.txt</c>, <c>llms-full.txt</c> and the Markdown versions of pages. Everything is off
/// until it is turned on.
/// </summary>
public sealed class LlmsTxtSettings
{
    /// <summary>
    /// The default number of items listed per content type.
    /// </summary>
    public const int DefaultItemsPerType = 25;

    /// <summary>
    /// The most items listed per content type.
    /// </summary>
    public const int MaxItemsPerType = 500;

    /// <summary>
    /// Gets or sets a value indicating whether the site serves <c>/llms.txt</c>.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the site serves <c>/llms-full.txt</c>, with the full Markdown of each
    /// listed page.
    /// </summary>
    public bool FullEnabled { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the site serves the Markdown version of its pages, at the page's URL
    /// with <c>.md</c> added and to requests that accept <c>text/markdown</c>.
    /// </summary>
    public bool MarkdownPagesEnabled { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether pages point to their Markdown version with a <c>link</c> element and a
    /// <c>Link</c> header.
    /// </summary>
    public bool AdvertiseMarkdown { get; set; } = true;

    /// <summary>
    /// Gets or sets the title of the file. The site name is used when it is empty.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets the short summary of the site, written as a block quote.
    /// </summary>
    public string Summary { get; set; }

    /// <summary>
    /// Gets or sets Markdown text written after the summary, such as what the site offers and how to use it.
    /// </summary>
    public string Details { get; set; }

    /// <summary>
    /// Gets or sets the title of the section of key links.
    /// </summary>
    public string KeyLinksTitle { get; set; }

    /// <summary>
    /// Gets or sets the key links, one per line, written as Markdown list items: <c>[Title](/path): notes</c>.
    /// </summary>
    public string KeyLinks { get; set; }

    /// <summary>
    /// Gets or sets the content types listed, one section per type, in this order.
    /// </summary>
    public string[] ContentTypes { get; set; } = [];

    /// <summary>
    /// Gets or sets the content types listed in the <c>Optional</c> section, which agents may skip.
    /// </summary>
    public string[] OptionalContentTypes { get; set; } = [];

    /// <summary>
    /// Gets or sets how many items, most recently changed first, each content type lists.
    /// </summary>
    public int ItemsPerType { get; set; } = DefaultItemsPerType;

    /// <summary>
    /// Gets or sets the most pages <c>llms-full.txt</c> writes in full.
    /// </summary>
    public int FullMaxItems { get; set; } = 200;

    /// <summary>
    /// Gets or sets the largest size of <c>llms-full.txt</c>, in kilobytes.
    /// </summary>
    public int FullMaxKilobytes { get; set; } = 2048;

    /// <summary>
    /// Gets or sets how long the files are kept before they are built again, in minutes. Publishing, unpublishing or
    /// removing a content item, and saving these settings, builds them again at once.
    /// </summary>
    public int CacheMinutes { get; set; } = 60;
}
