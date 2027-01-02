using CrestApps.OrchardCore.SiteBackups.Models;

namespace CrestApps.OrchardCore.SiteBackups.Core.Services;

/// <summary>
/// What a site is restored from.
/// </summary>
/// <param name="Database">The copy of the database.</param>
/// <param name="DatabaseFile">The file with that copy.</param>
/// <param name="RestorePointUtc">The UTC moment it shows.</param>
/// <param name="WriteFilesAsync">Writes the files of the site to a folder.</param>
public sealed record SiteRestoreContent(
    SiteBackupDatabase Database,
    string DatabaseFile,
    DateTime RestorePointUtc,
    Func<string, CancellationToken, Task> WriteFilesAsync);
