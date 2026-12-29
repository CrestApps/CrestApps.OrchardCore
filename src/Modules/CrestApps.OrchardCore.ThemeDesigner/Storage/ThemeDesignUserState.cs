namespace CrestApps.OrchardCore.ThemeDesigner.Storage;

/// <summary>
/// What one designer is doing.
/// </summary>
public sealed class ThemeDesignUserState
{
    /// <summary>
    /// Gets or sets the identifier of the profile the user works on.
    /// </summary>
    public string CurrentProfileId { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the profile the user sees while browsing the site, or <see langword="null"/>.
    /// </summary>
    public string PreviewProfileId { get; set; }
}
