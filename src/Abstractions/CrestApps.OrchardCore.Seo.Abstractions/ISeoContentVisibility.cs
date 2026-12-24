using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Seo;

/// <summary>
/// Decides whether a content item may be offered to search engines and AI agents: listed in <c>llms.txt</c>, served
/// as Markdown, sent to IndexNow and audited as a public page. Every feature asks it, so none can leak a draft, a
/// private page or a page that asks not to be indexed.
/// </summary>
public interface ISeoContentVisibility
{
    /// <summary>
    /// Decides whether a content item is a public page that may be offered to search engines and AI agents.
    /// </summary>
    /// <param name="contentItem">The content item, in the version to offer (normally the published one).</param>
    /// <returns>The decision, with the page's absolute URL when it has one.</returns>
    Task<SeoContentVisibilityResult> GetVisibilityAsync(ContentItem contentItem);
}

/// <summary>
/// Whether a content item may be offered to search engines and AI agents, and why not.
/// </summary>
public sealed class SeoContentVisibilityResult
{
    /// <summary>
    /// Gets a value indicating whether the content item is a public page.
    /// </summary>
    public bool IsVisible => Reason == SeoContentExclusionReason.None;

    /// <summary>
    /// Gets or sets why the content item is not offered, or <see cref="SeoContentExclusionReason.None"/>.
    /// </summary>
    public SeoContentExclusionReason Reason { get; set; }

    /// <summary>
    /// Gets or sets the absolute URL of the page: the canonical URL the SEO part sets, or the item's own URL.
    /// </summary>
    public string Url { get; set; }

    /// <summary>
    /// Gets or sets the path of the item's own page on this site, including the tenant's URL prefix, even when the
    /// SEO part sets a canonical URL elsewhere.
    /// </summary>
    public string Path { get; set; }

    /// <summary>
    /// Gets or sets the page title: the SEO part's title, or the item's display text.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets the page description from the SEO part, if any.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Creates a result for a content item that is not offered.
    /// </summary>
    /// <param name="reason">Why the content item is not offered.</param>
    /// <returns>The result.</returns>
    public static SeoContentVisibilityResult Excluded(SeoContentExclusionReason reason)
        => new()
        {
            Reason = reason,
        };
}

/// <summary>
/// Why a content item is not offered to search engines and AI agents.
/// </summary>
public enum SeoContentExclusionReason
{
    /// <summary>
    /// The content item is offered.
    /// </summary>
    None,

    /// <summary>
    /// The content item is not published.
    /// </summary>
    NotPublished,

    /// <summary>
    /// The content item has no page of its own.
    /// </summary>
    NoUrl,

    /// <summary>
    /// Anonymous visitors may not view the content item.
    /// </summary>
    NotPublic,

    /// <summary>
    /// The SEO part asks search engines not to index the page, or not to render its SEO data.
    /// </summary>
    NoIndex,

    /// <summary>
    /// The content item is excluded from the sitemaps.
    /// </summary>
    ExcludedFromSitemap,

    /// <summary>
    /// An editor excluded the content item on its Search Optimization part.
    /// </summary>
    ExcludedByEditor,

    /// <summary>
    /// The site settings exclude the content item or its content type.
    /// </summary>
    ExcludedBySettings,
}
