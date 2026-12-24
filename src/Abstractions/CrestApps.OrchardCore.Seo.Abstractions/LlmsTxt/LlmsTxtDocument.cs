using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Seo.LlmsTxt;

/// <summary>
/// The content of the site's <c>llms.txt</c> file, before it is written as Markdown: a title, a summary, free
/// paragraphs, then sections of links, as the llms.txt proposal (<see href="https://llmstxt.org"/>) describes them.
/// </summary>
public sealed class LlmsTxtDocument
{
    private readonly List<LlmsTxtSection> _sections = [];

    /// <summary>
    /// Gets or sets the title, written as the file's only level 1 heading. The site name is used when it is empty.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets the short summary, written as a block quote under the title.
    /// </summary>
    public string Summary { get; set; }

    /// <summary>
    /// Gets the Markdown paragraphs written between the summary and the first section.
    /// </summary>
    public IList<string> Details { get; } = [];

    /// <summary>
    /// Gets the sections, in the order they were added. The writer sorts them by <see cref="LlmsTxtSection.Order"/>.
    /// </summary>
    public IReadOnlyList<LlmsTxtSection> Sections => _sections;

    /// <summary>
    /// Gets the section with the given key, or adds it. Providers that use the same key add to the same section.
    /// </summary>
    /// <param name="key">The key that identifies the section, such as <c>type:BlogPost</c>.</param>
    /// <param name="title">The title of the section, used when it is added.</param>
    /// <param name="order">The order of the section, used when it is added. Lower values come first.</param>
    /// <returns>The section.</returns>
    public LlmsTxtSection GetOrAddSection(string key, string title, int order = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        var section = _sections.FirstOrDefault(section => string.Equals(section.Key, key, StringComparison.OrdinalIgnoreCase));

        if (section is null)
        {
            section = new LlmsTxtSection(key)
            {
                Title = title,
                Order = order,
            };

            _sections.Add(section);
        }

        return section;
    }
}

/// <summary>
/// A section of the <c>llms.txt</c> file: a level 2 heading and a list of links.
/// </summary>
public sealed class LlmsTxtSection
{
    /// <summary>
    /// Initializes a new instance of the <see cref="LlmsTxtSection"/> class.
    /// </summary>
    /// <param name="key">The key that identifies the section.</param>
    public LlmsTxtSection(string key)
    {
        Key = key;
    }

    /// <summary>
    /// Gets the key that identifies the section.
    /// </summary>
    public string Key { get; }

    /// <summary>
    /// Gets or sets the title of the section.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets the order of the section. Lower values come first.
    /// </summary>
    public int Order { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the links can be skipped when a shorter context is needed. Such links are
    /// written under the special <c>Optional</c> section of the proposal.
    /// </summary>
    public bool Optional { get; set; }

    /// <summary>
    /// Gets or sets the Markdown text written under the heading, before the links.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets the links of the section.
    /// </summary>
    public IList<LlmsTxtLink> Links { get; } = [];
}

/// <summary>
/// A link of an <c>llms.txt</c> section, written as <c>- [Title](Url): Notes</c>.
/// </summary>
public sealed class LlmsTxtLink
{
    /// <summary>
    /// Gets or sets the text of the link.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets the absolute URL of the page.
    /// </summary>
    public string Url { get; set; }

    /// <summary>
    /// Gets or sets the absolute URL of the page's Markdown version, when the site serves one. The link points at it.
    /// </summary>
    public string MarkdownUrl { get; set; }

    /// <summary>
    /// Gets or sets the short notes written after the link, such as the page's description.
    /// </summary>
    public string Notes { get; set; }

    /// <summary>
    /// Gets or sets the culture of the page, when the site has several.
    /// </summary>
    public string Culture { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the content item the link points at, if any.
    /// </summary>
    public string ContentItemId { get; set; }

    /// <summary>
    /// Gets or sets the content item, if any, so the full variant can write its Markdown.
    /// </summary>
    public ContentItem ContentItem { get; set; }

    /// <summary>
    /// Gets or sets when the page last changed.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }
}
