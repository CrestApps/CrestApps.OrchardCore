namespace CrestApps.OrchardCore.SiteBackups.Models;

/// <summary>
/// A site that can be backed up, with what its plan says about backups.
/// </summary>
/// <param name="SiteId">The identifier of the site.</param>
/// <param name="Name">The name people know it by.</param>
/// <param name="EveryHours">The hours between two backups that its plan promises, 0 for none, or <see langword="null"/> for what the settings say.</param>
/// <param name="KeepDays">The days a daily backup is kept that its plan promises, or <see langword="null"/> for what the settings say.</param>
public sealed record SiteBackupSubject(string SiteId, string Name, long? EveryHours, long? KeepDays);
