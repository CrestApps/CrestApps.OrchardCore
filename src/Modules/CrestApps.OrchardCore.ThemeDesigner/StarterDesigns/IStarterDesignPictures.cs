namespace CrestApps.OrchardCore.ThemeDesigner.StarterDesigns;

/// <summary>
/// The pictures a starter design can show. A site without a media library has none.
/// </summary>
internal interface IStarterDesignPictures
{
    /// <summary>
    /// Gets whether the media library has a file.
    /// </summary>
    /// <param name="path">The path of the file in the library.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<bool> ExistsAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets whether the signed-in user may look through the library to choose one.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<bool> CanChooseAsync(CancellationToken cancellationToken = default);
}
