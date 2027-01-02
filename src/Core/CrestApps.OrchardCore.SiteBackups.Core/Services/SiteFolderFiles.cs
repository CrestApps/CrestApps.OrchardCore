namespace CrestApps.OrchardCore.SiteBackups.Core.Services;

/// <summary>
/// Lists the files of a site's folder that belong in a backup.
/// </summary>
internal static class SiteFolderFiles
{
    // The host keeps the connection string and other secrets of its own there. A restored site gets the ones of its new
    // place.
    private const string HostSettingsFile = "appsettings.json";

    // A search index holds this while it is written. It is empty.
    private const string LockFile = "write.lock";

    /// <summary>
    /// Lists the files. A folder directly in the site's folder may be a link the host's administrator made, such as to a
    /// disk for media, and is followed. Other links are not, as they could lead to the files of another site.
    /// </summary>
    /// <param name="root">The site's folder.</param>
    /// <param name="excluded">Full paths of files to leave out.</param>
    /// <param name="skipped">Takes the paths of links and of folders that can't be read.</param>
    /// <returns>The files and their paths in the site's folder, with forward slashes.</returns>
    public static IEnumerable<(string Path, FileInfo File)> List(string root, IReadOnlySet<string> excluded, ICollection<string> skipped)
    {
        if (!Directory.Exists(root))
        {
            yield break;
        }

        var folders = new Stack<(DirectoryInfo Folder, string Path)>();
        folders.Push((new DirectoryInfo(root), string.Empty));

        while (folders.TryPop(out var current))
        {
            FileSystemInfo[] entries;

            try
            {
                entries = current.Folder.GetFileSystemInfos();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                skipped.Add(current.Path);

                continue;
            }

            foreach (var entry in entries.OrderBy(entry => entry.Name, StringComparer.Ordinal))
            {
                var isAtRoot = current.Path.Length == 0;
                var path = isAtRoot ? entry.Name : $"{current.Path}/{entry.Name}";

                if (entry.LinkTarget is not null && !(isAtRoot && entry is DirectoryInfo))
                {
                    skipped.Add(path);
                }
                else if (entry is DirectoryInfo folder)
                {
                    folders.Push((folder, path));
                }
                else if (entry is FileInfo file &&
                    !excluded.Contains(file.FullName) &&
                    !(isAtRoot && string.Equals(file.Name, HostSettingsFile, StringComparison.OrdinalIgnoreCase)) &&
                    !string.Equals(file.Name, LockFile, StringComparison.Ordinal))
                {
                    yield return (path, file);
                }
            }
        }
    }
}
