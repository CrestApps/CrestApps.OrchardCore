using CrestApps.OrchardCore.SiteBackups.Models;

namespace CrestApps.OrchardCore.SiteBackups.Core.Services;

/// <summary>
/// Chooses the files a site had at a moment between two backups. Each file is the newest version that isn't from after the
/// moment: from the site's folder now, from the backup after the moment, or from the one before it. A file that was deleted
/// between the backup before and the moment comes back as well, as nothing says when it went.
/// </summary>
internal static class SiteMomentFiles
{
    /// <summary>
    /// Chooses the files.
    /// </summary>
    /// <param name="before">The newest backup that isn't from after the moment, or <see langword="null"/>.</param>
    /// <param name="after">The oldest backup from after the moment, or <see langword="null"/>.</param>
    /// <param name="live">The files of the site now.</param>
    /// <param name="momentUtc">The UTC moment.</param>
    /// <returns>The files from backups, and the files from the site's folder.</returns>
    public static (List<SiteBackupFile> Stored, List<(string Path, FileInfo File)> Live) Choose(
        SiteBackupManifest before,
        SiteBackupManifest after,
        IEnumerable<(string Path, FileInfo File)> live,
        DateTime momentUtc)
    {
        var stored = new Dictionary<string, SiteBackupFile>(StringComparer.Ordinal);
        var current = new Dictionary<string, FileInfo>(StringComparer.Ordinal);

        foreach (var file in before?.Files ?? [])
        {
            stored[file.Path] = file;
        }

        foreach (var file in (after?.Files ?? []).Where(file => file.ModifiedUtc <= momentUtc))
        {
            if (!stored.TryGetValue(file.Path, out var known) || file.ModifiedUtc > known.ModifiedUtc)
            {
                stored[file.Path] = file;
            }
        }

        foreach (var (path, file) in live.Where(file => file.File.LastWriteTimeUtc <= momentUtc))
        {
            if (!stored.TryGetValue(path, out var known) || file.LastWriteTimeUtc > known.ModifiedUtc)
            {
                stored.Remove(path);
                current[path] = file;
            }
        }

        return ([.. stored.Values], [.. current.Select(pair => (pair.Key, pair.Value))]);
    }
}
