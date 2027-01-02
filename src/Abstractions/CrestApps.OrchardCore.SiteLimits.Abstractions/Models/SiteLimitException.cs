namespace CrestApps.OrchardCore.SiteLimits.Models;

/// <summary>
/// A higher limit for a while, which the operator of the site granted.
/// </summary>
/// <param name="EndsOn">The last day it applies, in the site's time zone.</param>
/// <param name="Reason">Why it was granted.</param>
public sealed record SiteLimitException(DateOnly EndsOn, string Reason);
