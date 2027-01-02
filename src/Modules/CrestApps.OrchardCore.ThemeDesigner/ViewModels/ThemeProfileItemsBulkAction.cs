namespace CrestApps.OrchardCore.ThemeDesigner.ViewModels;

/// <summary>
/// What to do with the chosen items of a profile.
/// </summary>
public enum ThemeProfileItemsBulkAction
{
    None,

    /// <summary>
    /// Take the profile's items out of it.
    /// </summary>
    Remove,

    /// <summary>
    /// Take the profile's items back to how they were last published.
    /// </summary>
    Revert,

    /// <summary>
    /// Copy the site's own items into the profile.
    /// </summary>
    Copy,
}
