namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// The profile a page is rendered with.
/// </summary>
public sealed class ActiveThemeProfile
{
    /// <summary>
    /// Gets the identifier of the profile.
    /// </summary>
    public string ProfileId { get; init; }

    /// <summary>
    /// Gets the name of the profile.
    /// </summary>
    public string Name { get; init; }

    /// <summary>
    /// Gets the items the page is rendered with.
    /// </summary>
    public ThemeProfileContent Content { get; init; }

    /// <summary>
    /// Gets whether the viewer previews the profile as it is being worked on. Everyone else sees the published one.
    /// </summary>
    public bool IsPreview { get; init; }

    /// <summary>
    /// Gets whether the page is one that manages the profiles. It shows the admin as it is without what the profile adds to it,
    /// so a profile that makes the admin unusable can still be corrected or taken down there.
    /// </summary>
    public bool LeavesAdminAlone { get; init; }
}
