namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Renders a page of the site as the signed-in designer, with the profile they preview, so a designer or the AI can check
/// what a change looks like before publishing it.
/// </summary>
/// <remarks>
/// The page is rendered in a request of its own. Commit what the current request changed first: the page doesn't see it
/// otherwise, and it can wait for the transaction of the current request until it fails.
/// </remarks>
public interface IThemePagePreviewer
{
    /// <summary>
    /// Renders the page at <paramref name="path"/>, a path on this site, as the signed-in user.
    /// </summary>
    /// <param name="path">The path of the page, such as <c>/</c>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The page, or <see langword="null"/> when the path isn't a page of this site or no user is signed in.</returns>
    Task<ThemePagePreview> RenderAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>
    /// Requests an address a page of this site links to, as the signed-in user, and reads only the status it answers with.
    /// </summary>
    /// <param name="address">The path as the page writes it, with the site's own prefix.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The status, or <see langword="null"/> when the address isn't on this site or didn't answer.</returns>
    Task<int?> GetStatusAsync(string address, CancellationToken cancellationToken = default);
}
