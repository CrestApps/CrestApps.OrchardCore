namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Which items a profile's page lists.
/// </summary>
public enum ThemeProfileItemShow
{
    /// <summary>
    /// The profile's items, and what the site has of its own underneath.
    /// </summary>
    All,

    /// <summary>
    /// The profile's items.
    /// </summary>
    Profile,

    /// <summary>
    /// The profile's items that changed since it was last published.
    /// </summary>
    Changed,

    /// <summary>
    /// What the site has of its own, made outside the profiles.
    /// </summary>
    Site,

    /// <summary>
    /// The items the profile had and has no more. Their history has every save, so they can be taken back.
    /// </summary>
    TakenOut,
}
