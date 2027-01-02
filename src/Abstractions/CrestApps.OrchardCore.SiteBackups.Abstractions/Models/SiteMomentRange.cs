namespace CrestApps.OrchardCore.SiteBackups.Models;

/// <summary>
/// The moments a site can be restored to.
/// </summary>
/// <param name="FromUtc">The earliest UTC moment.</param>
/// <param name="ToUtc">The latest UTC moment.</param>
public sealed record SiteMomentRange(DateTime FromUtc, DateTime ToUtc);
