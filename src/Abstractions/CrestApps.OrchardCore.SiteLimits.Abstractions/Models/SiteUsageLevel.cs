namespace CrestApps.OrchardCore.SiteLimits.Models;

/// <summary>
/// How much of a limit is used.
/// </summary>
public enum SiteUsageLevel
{
    /// <summary>
    /// There is no limit, or there is plenty left.
    /// </summary>
    Fine,

    /// <summary>
    /// At least 80% is used.
    /// </summary>
    Near,

    /// <summary>
    /// At least 95% is used.
    /// </summary>
    VeryNear,

    /// <summary>
    /// Nothing is left.
    /// </summary>
    Reached,
}
