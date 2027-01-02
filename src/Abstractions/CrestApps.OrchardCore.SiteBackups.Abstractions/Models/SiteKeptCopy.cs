namespace CrestApps.OrchardCore.SiteBackups.Models;

/// <summary>
/// What a site was before it was restored.
/// </summary>
/// <param name="PlaceId">The identifier.</param>
/// <param name="SinceUtc">The UTC time the site stopped using it.</param>
public sealed record SiteKeptCopy(string PlaceId, DateTime SinceUtc);
