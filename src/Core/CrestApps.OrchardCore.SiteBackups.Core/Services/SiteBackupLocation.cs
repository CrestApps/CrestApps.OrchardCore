namespace CrestApps.OrchardCore.SiteBackups.Core.Services;

/// <summary>
/// A backup in the store.
/// </summary>
/// <param name="BackupId">The identifier of the backup.</param>
/// <param name="TakenUtc">The UTC moment it shows, to the second.</param>
/// <param name="Path">The path of its manifest.</param>
public sealed record SiteBackupLocation(string BackupId, DateTime TakenUtc, string Path);
