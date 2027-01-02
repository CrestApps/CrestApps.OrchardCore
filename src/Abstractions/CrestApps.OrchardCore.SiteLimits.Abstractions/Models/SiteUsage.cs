namespace CrestApps.OrchardCore.SiteLimits.Models;

/// <summary>
/// What a site uses of one kind of limit.
/// </summary>
/// <param name="Kind">The kind of limit.</param>
/// <param name="Limit">The limit that applies today, or <see langword="null"/> when there is none.</param>
/// <param name="Used">What is used, or <see langword="null"/> when nothing on this site counts it.</param>
public sealed record SiteUsage(string Kind, long? Limit, long? Used)
{
    /// <summary>
    /// Gets the exception that gives the limit, or <see langword="null"/> when it is the limit of the plan.
    /// </summary>
    public SiteLimitException Exception { get; init; }

    /// <summary>
    /// Gets what is left, or <see langword="null"/> when there is no limit or nothing counts it.
    /// </summary>
    public long? Left => Limit is { } limit && Used is { } used ? Math.Max(0, limit - used) : null;

    /// <summary>
    /// Gets how much of the limit is used.
    /// </summary>
    public SiteUsageLevel Level
    {
        get
        {
            if (Limit is not { } limit || Used is not { } used)
            {
                return SiteUsageLevel.Fine;
            }

            return used >= limit
                ? SiteUsageLevel.Reached
                : used >= limit * 0.95m
                    ? SiteUsageLevel.VeryNear
                    : used >= limit * 0.8m ? SiteUsageLevel.Near : SiteUsageLevel.Fine;
        }
    }
}
