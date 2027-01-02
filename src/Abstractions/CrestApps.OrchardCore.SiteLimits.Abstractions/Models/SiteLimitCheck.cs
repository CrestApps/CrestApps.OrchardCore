namespace CrestApps.OrchardCore.SiteLimits.Models;

/// <summary>
/// The answer to whether there is room for more.
/// </summary>
/// <param name="IsAllowed">Whether there is room.</param>
/// <param name="Usage">What is used of the limit, without what was asked for.</param>
public sealed record SiteLimitCheck(bool IsAllowed, SiteUsage Usage)
{
    /// <summary>
    /// Gets a value indicating whether it was refused only because other checks of the same kind were being answered. Ask again.
    /// </summary>
    public bool IsBusy { get; init; }
}
