namespace CrestApps.OrchardCore.SiteBackups.Core.Services;

/// <summary>
/// A folder for one backup, which is deleted when it is disposed.
/// </summary>
public sealed class SiteBackupWorkFolder : IDisposable
{
    private readonly Action<string> _delete;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteBackupWorkFolder"/> class.
    /// </summary>
    /// <param name="path">The folder.</param>
    /// <param name="delete">Deletes it.</param>
    internal SiteBackupWorkFolder(string path, Action<string> delete)
    {
        Path = path;
        _delete = delete;
    }

    /// <summary>
    /// Gets the folder.
    /// </summary>
    public string Path { get; }

    /// <inheritdoc/>
    public void Dispose()
        => _delete(Path);
}
