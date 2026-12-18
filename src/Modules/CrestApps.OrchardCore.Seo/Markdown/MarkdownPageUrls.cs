namespace CrestApps.OrchardCore.Seo.Markdown;

/// <summary>
/// Maps a page's URL to the URL of its Markdown version, and back: <c>/blog/post</c> to <c>/blog/post.md</c>, and the
/// home page to <c>/index.md</c>, as the llms.txt proposal suggests.
/// </summary>
internal static class MarkdownPageUrls
{
    /// <summary>
    /// The extension of the Markdown version of a page.
    /// </summary>
    public const string Extension = ".md";

    /// <summary>
    /// The file name of the home page's Markdown version.
    /// </summary>
    public const string HomeFileName = "index.md";

    /// <summary>
    /// Gets the URL or path of a page's Markdown version.
    /// </summary>
    /// <param name="pageUrl">The absolute URL or the path of the page.</param>
    /// <returns>The URL or path of the Markdown version, or <see langword="null"/> when <paramref name="pageUrl"/> is empty.</returns>
    public static string ToMarkdownUrl(string pageUrl)
    {
        if (string.IsNullOrWhiteSpace(pageUrl))
        {
            return null;
        }

        var queryStart = pageUrl.IndexOfAny(['?', '#']);
        var url = queryStart >= 0
            ? pageUrl[..queryStart]
            : pageUrl;

        return url.EndsWith('/')
            ? url + HomeFileName
            : url + Extension;
    }

    /// <summary>
    /// Gets the path of the page a Markdown path stands for, relative to the tenant: <c>/blog/post.md</c> gives
    /// <c>/blog/post</c> and <c>/index.md</c> gives <c>/</c>.
    /// </summary>
    /// <param name="markdownPath">The path of the Markdown version, relative to the tenant.</param>
    /// <param name="pagePath">The path of the page.</param>
    /// <returns><see langword="true"/> when the path is a Markdown path.</returns>
    public static bool TryGetPagePath(string markdownPath, out string pagePath)
    {
        pagePath = null;

        if (string.IsNullOrEmpty(markdownPath) ||
            !markdownPath.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) ||
            markdownPath.Length <= Extension.Length + 1)
        {
            return false;
        }

        if (markdownPath.EndsWith("/" + HomeFileName, StringComparison.OrdinalIgnoreCase))
        {
            pagePath = markdownPath[..^HomeFileName.Length];

            return true;
        }

        pagePath = markdownPath[..^Extension.Length];

        return true;
    }
}
