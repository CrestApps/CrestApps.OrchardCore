using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Seo.Audits;

/// <summary>
/// A page being audited and what is known about it. It is built once per audit and shared by the checks.
/// </summary>
public sealed class SeoAuditContext
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SeoAuditContext"/> class.
    /// </summary>
    /// <param name="contentItem">The content item the page shows.</param>
    /// <param name="page">The fetched page.</param>
    /// <param name="baseUrl">The absolute URL of the tenant, without a trailing slash.</param>
    public SeoAuditContext(ContentItem contentItem, SeoPage page, string baseUrl)
    {
        ArgumentNullException.ThrowIfNull(contentItem);
        ArgumentNullException.ThrowIfNull(page);

        ContentItem = contentItem;
        Page = page;
        BaseUrl = baseUrl;
    }

    /// <summary>
    /// Gets the content item the page shows.
    /// </summary>
    public ContentItem ContentItem { get; }

    /// <summary>
    /// Gets the fetched page.
    /// </summary>
    public SeoPage Page { get; }

    /// <summary>
    /// Gets the absolute URL of the tenant, without a trailing slash.
    /// </summary>
    public string BaseUrl { get; }

    /// <summary>
    /// Gets or sets the URL the page should be found at: its canonical URL, or its own.
    /// </summary>
    public string ExpectedUrl { get; set; }

    /// <summary>
    /// Gets or sets the culture of the content item, or <see langword="null"/>.
    /// </summary>
    public string Culture { get; set; }

    /// <summary>
    /// Gets or sets the phrase the page should be found for, or <see langword="null"/> when the editor gave none.
    /// </summary>
    public string FocusKeyphrase { get; set; }

    /// <summary>
    /// Gets or sets the questions the page answers.
    /// </summary>
    public IList<string> TargetQuestions { get; set; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether the page is a cornerstone page, which is held to higher thresholds.
    /// </summary>
    public bool Cornerstone { get; set; }

    /// <summary>
    /// Gets or sets the statistics of the main text.
    /// </summary>
    public TextStatistics Statistics { get; set; }

    /// <summary>
    /// Gets or sets the schema.org type of the page's main entity, such as <c>BlogPosting</c>, or <see langword="null"/>.
    /// </summary>
    public string SchemaType { get; set; }

    /// <summary>
    /// Gets or sets the thresholds of the audit.
    /// </summary>
    public SeoAuditThresholds Thresholds { get; set; } = new();

    /// <summary>
    /// Gets the values other services add for the checks, such as whether the page is listed in llms.txt.
    /// </summary>
    public IDictionary<string, object> Properties { get; } = new Dictionary<string, object>(StringComparer.Ordinal);
}

/// <summary>
/// The thresholds the content checks use.
/// </summary>
public sealed class SeoAuditThresholds
{
    /// <summary>
    /// Gets or sets the fewest words of a page.
    /// </summary>
    public int MinimumWords { get; set; } = 300;

    /// <summary>
    /// Gets or sets the fewest words of a cornerstone page.
    /// </summary>
    public int MinimumCornerstoneWords { get; set; } = 900;

    /// <summary>
    /// Gets or sets the shortest title, in characters.
    /// </summary>
    public int MinimumTitleLength { get; set; } = 30;

    /// <summary>
    /// Gets or sets the longest title, in characters.
    /// </summary>
    public int MaximumTitleLength { get; set; } = 60;

    /// <summary>
    /// Gets or sets the shortest meta description, in characters.
    /// </summary>
    public int MinimumDescriptionLength { get; set; } = 70;

    /// <summary>
    /// Gets or sets the longest meta description, in characters.
    /// </summary>
    public int MaximumDescriptionLength { get; set; } = 160;

    /// <summary>
    /// Gets or sets the most words of a section without a subheading.
    /// </summary>
    public int MaximumSectionWords { get; set; } = 300;

    /// <summary>
    /// Gets or sets the lowest Flesch Reading Ease of English text.
    /// </summary>
    public double MinimumReadingEase { get; set; } = 60;
}
