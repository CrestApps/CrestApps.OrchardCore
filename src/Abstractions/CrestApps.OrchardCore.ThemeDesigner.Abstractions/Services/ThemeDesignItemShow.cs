namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Which appearance customizations a list shows.
/// </summary>
public enum ThemeDesignItemShow
{
    /// <summary>
    /// What is live and what the user's draft changes.
    /// </summary>
    All,

    /// <summary>
    /// Only what the user's draft changes.
    /// </summary>
    Draft,

    /// <summary>
    /// Only what is live.
    /// </summary>
    Live,
}
