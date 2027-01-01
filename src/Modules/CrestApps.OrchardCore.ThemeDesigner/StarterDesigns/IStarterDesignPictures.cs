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
    Task<bool> ExistsAsync(string path);

    /// <summary>
    /// Gets whether the signed-in user may look through the library to choose one.
    /// </summary>
    Task<bool> CanChooseAsync();
}
