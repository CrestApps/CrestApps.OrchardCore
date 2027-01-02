namespace CrestApps.OrchardCore.SiteBackups.Models;

/// <summary>
/// An empty database and folder beside a site, for a restored copy. Its connection string is a secret.
/// </summary>
/// <param name="PlaceId">The identifier.</param>
/// <param name="Folder">The folder, which is empty.</param>
/// <param name="Database">The database, which is empty.</param>
public sealed record SiteRestorePlace(string PlaceId, string Folder, SiteDatabase Database);
