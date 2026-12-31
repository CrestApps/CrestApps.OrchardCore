namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Tells which profile the current page is rendered with, so a module can show the items of its own kind.
/// </summary>
public interface IThemeProfileContext
{
    /// <summary>
    /// Gets the profile the viewer previews, else the published one, or <see langword="null"/> when there is neither. It
    /// is worked out once per request and only to be read.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<ActiveThemeProfile> GetActiveAsync(CancellationToken cancellationToken = default);
}
