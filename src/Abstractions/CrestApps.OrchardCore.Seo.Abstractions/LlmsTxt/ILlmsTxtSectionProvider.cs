namespace CrestApps.OrchardCore.Seo.LlmsTxt;

/// <summary>
/// Adds to the site's <c>llms.txt</c> file. Modules implement it to list what they own, such as a product catalog or
/// the site's ask endpoint. Register it in a startup that requires the Advanced SEO feature (<see cref="StructuredDataConstants.Feature.Area"/>).
/// </summary>
/// <remarks>
/// Providers run in ascending <see cref="Order"/>. A provider adds sections with
/// <see cref="LlmsTxtDocument.GetOrAddSection(string, string, int)"/> and links to them. Before it lists a content
/// item, it asks <see cref="ISeoContentVisibility"/> whether the item may be listed, so no provider lists a draft, a
/// private page or a page that asks not to be indexed. The writer removes links to the same URL.
/// </remarks>
public interface ILlmsTxtSectionProvider
{
    /// <summary>
    /// Gets the order the provider runs in. Lower values run first.
    /// </summary>
    int Order => 0;

    /// <summary>
    /// Adds sections, links or text to the document.
    /// </summary>
    /// <param name="context">The context of the file being built.</param>
    /// <returns>A task that completes when the provider is done.</returns>
    Task ContributeAsync(LlmsTxtBuildContext context);
}

/// <summary>
/// The context in which the <c>llms.txt</c> file is built.
/// </summary>
public sealed class LlmsTxtBuildContext
{
    /// <summary>
    /// Initializes a new instance of the <see cref="LlmsTxtBuildContext"/> class.
    /// </summary>
    /// <param name="variant">Which file is built.</param>
    /// <param name="baseUrl">The absolute URL of the site, without a trailing slash.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public LlmsTxtBuildContext(LlmsTxtVariant variant, string baseUrl, CancellationToken cancellationToken)
    {
        Variant = variant;
        BaseUrl = baseUrl;
        CancellationToken = cancellationToken;
    }

    /// <summary>
    /// Gets which file is built.
    /// </summary>
    public LlmsTxtVariant Variant { get; }

    /// <summary>
    /// Gets the absolute URL of the site, without a trailing slash.
    /// </summary>
    public string BaseUrl { get; }

    /// <summary>
    /// Gets the document the providers fill.
    /// </summary>
    public LlmsTxtDocument Document { get; } = new();

    /// <summary>
    /// Gets the cancellation token.
    /// </summary>
    public CancellationToken CancellationToken { get; }

    /// <summary>
    /// Turns a path of the site, such as <c>/about</c> or <c>~/about</c>, into an absolute URL. Absolute URLs are
    /// returned as they are.
    /// </summary>
    /// <param name="pathOrUrl">The path or URL.</param>
    /// <returns>The absolute URL, or <see langword="null"/> when <paramref name="pathOrUrl"/> is empty.</returns>
    public string ToAbsoluteUrl(string pathOrUrl)
    {
        if (string.IsNullOrWhiteSpace(pathOrUrl))
        {
            return null;
        }

        if (Uri.TryCreate(pathOrUrl, UriKind.Absolute, out var absolute) && (absolute.Scheme == Uri.UriSchemeHttp || absolute.Scheme == Uri.UriSchemeHttps))
        {
            return pathOrUrl;
        }

        var path = pathOrUrl.StartsWith("~/", StringComparison.Ordinal)
            ? pathOrUrl[1..]
            : pathOrUrl;

        if (!path.StartsWith('/'))
        {
            path = "/" + path;
        }

        return BaseUrl + path;
    }
}

/// <summary>
/// The files of the llms.txt proposal.
/// </summary>
public enum LlmsTxtVariant
{
    /// <summary>
    /// <c>/llms.txt</c>: the sections and their links.
    /// </summary>
    Index,

    /// <summary>
    /// <c>/llms-full.txt</c>: the sections with the full Markdown of each listed page.
    /// </summary>
    Full,
}
