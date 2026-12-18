using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Seo.Markdown;

/// <summary>
/// Writes a content item's main content as Markdown, the way AI agents read it: for the page's Markdown version,
/// <c>llms-full.txt</c>, the SEO audit and AI tools. It asks the <see cref="IContentMarkdownProvider"/>s first, then
/// converts the item's rendered display.
/// </summary>
public interface IContentMarkdownRenderer
{
    /// <summary>
    /// Writes a content item's main content as Markdown, without front matter.
    /// </summary>
    /// <param name="contentItem">The content item.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The Markdown, or <see langword="null"/> when the item has no content to write.</returns>
    Task<string> RenderAsync(ContentItem contentItem, CancellationToken cancellationToken = default);
}

/// <summary>
/// Writes the Markdown of the content items a module knows best, such as the source of a Markdown body, instead of
/// converting their rendered HTML.
/// </summary>
public interface IContentMarkdownProvider
{
    /// <summary>
    /// Gets the order the provider is asked in. Lower values are asked first; the first Markdown returned is used.
    /// </summary>
    int Order => 0;

    /// <summary>
    /// Writes a content item's main content as Markdown.
    /// </summary>
    /// <param name="contentItem">The content item.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The Markdown, or <see langword="null"/> to let the next provider, or the HTML conversion, write it.</returns>
    Task<string> GetMarkdownAsync(ContentItem contentItem, CancellationToken cancellationToken);
}
