using System.Runtime.CompilerServices;
using CrestApps.OrchardCore.SiteBackups.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.SiteBackups.Core.Stores;

/// <summary>
/// Keeps backups in a folder, which should be a mounted volume of another server.
/// </summary>
public sealed class FolderSiteBackupStore : ISiteBackupStore
{
    private const string IncompletePrefix = ".incomplete-";

    // A write takes at most as long as a backup may take. Anything older was cut off.
    private static readonly TimeSpan _minimumIncompleteAge = TimeSpan.FromDays(1);

    private readonly SiteBackupsOptions _options;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="FolderSiteBackupStore"/> class.
    /// </summary>
    /// <param name="options">The host's configuration.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    public FolderSiteBackupStore(IOptions<SiteBackupsOptions> options, IClock clock, ILogger<FolderSiteBackupStore> logger)
    {
        ArgumentNullException.ThrowIfNull(options);

        _options = options.Value;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<string> CheckAsync(bool hasBackups, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_options.Folder))
        {
            return SiteBackupErrors.NoFolder;
        }

        if (!Path.IsPathFullyQualified(_options.Folder))
        {
            return SiteBackupErrors.FolderUnavailable;
        }

        try
        {
            // The mount point of a disk that isn't mounted is an empty folder of the server's own disk, or not there.
            if (hasBackups && !Directory.Exists(Resolve("sites")))
            {
                return SiteBackupErrors.FolderEmpty;
            }

            CreateFolder(_options.Folder);

            var probe = Path.Combine(_options.Folder, IncompletePrefix + Guid.NewGuid().ToString("N"));
            await File.WriteAllTextAsync(probe, "Backups of sites are kept in this folder.", cancellationToken);
            File.Delete(probe);

            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(exception, "The folder of the backups can't be used.");

            return DiskErrors.IsFull(exception) ? SiteBackupErrors.DiskFull : SiteBackupErrors.FolderUnavailable;
        }
    }

    /// <inheritdoc/>
    public async Task<long> WriteAsync(string path, Func<Stream, CancellationToken, Task> write, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(write);

        var target = Resolve(path);
        var folder = Path.GetDirectoryName(target);
        var incomplete = Path.Combine(folder, IncompletePrefix + Guid.NewGuid().ToString("N"));

        try
        {
            CreateFolder(folder);

            long length;

            await using (var stream = new FileStream(incomplete, CreateOptions()))
            {
                await write(stream, cancellationToken);
                await stream.FlushAsync(cancellationToken);

                // It has to be on the disk before it gets its name, or a power cut could leave the name with nothing in it.
                stream.Flush(flushToDisk: true);
                length = stream.Length;
            }

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(incomplete, target, overwrite: true);

            return length;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            TryDelete(incomplete);

            throw new SiteBackupException(DiskErrors.IsFull(exception) ? SiteBackupErrors.DiskFull : SiteBackupErrors.FolderUnavailable, "A part of the backup couldn't be stored.", exception);
        }
        catch
        {
            TryDelete(incomplete);

            throw;
        }
    }

    /// <inheritdoc/>
    public Task<Stream> OpenReadAsync(string path, CancellationToken cancellationToken = default)
    {
        try
        {
            return Task.FromResult<Stream>(new FileStream(Resolve(path), new FileStreamOptions
            {
                Mode = FileMode.Open,
                Access = FileAccess.Read,
                Share = FileShare.Read | FileShare.Delete,
                Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
            }));
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return Task.FromResult<Stream>(null);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new SiteBackupException(SiteBackupErrors.FolderUnavailable, "A part of the backup couldn't be opened.", exception);
        }
    }

    /// <inheritdoc/>
    public async IAsyncEnumerable<string> ListAsync(string folder, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        // Listing the folder of a slow volume holds the thread, so it doesn't hold the one of the caller.
        foreach (var file in await Task.Run(() => ListFiles(folder).Where(file => !IsIncomplete(file)).ToList(), cancellationToken))
        {
            yield return Path.GetRelativePath(_options.Folder, file).Replace(Path.DirectorySeparatorChar, '/');
        }
    }

    /// <inheritdoc/>
    public Task DeleteAsync(string path, CancellationToken cancellationToken = default)
    {
        try
        {
            File.Delete(Resolve(path));
        }
        catch (DirectoryNotFoundException)
        {
            // It is gone.
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new SiteBackupException(SiteBackupErrors.FolderUnavailable, "A part of the backup couldn't be deleted.", exception);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task PurgeIncompleteAsync(string folder, CancellationToken cancellationToken = default)
    {
        var before = _clock.UtcNow - _minimumIncompleteAge;

        foreach (var file in ListFiles(folder).Where(IsIncomplete).ToList())
        {
            if (File.GetLastWriteTimeUtc(file) < before)
            {
                TryDelete(file);
            }
        }

        return Task.CompletedTask;
    }

    private IEnumerable<string> ListFiles(string folder)
    {
        var path = Resolve(folder);

        return Directory.Exists(path)
            ? Directory.EnumerateFiles(path, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false })
            : [];
    }

    private static bool IsIncomplete(string file)
        => Path.GetFileName(file).StartsWith(IncompletePrefix, StringComparison.Ordinal);

    private string Resolve(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        if (string.IsNullOrWhiteSpace(_options.Folder))
        {
            throw new SiteBackupException(SiteBackupErrors.NoFolder);
        }

        var root = Path.GetFullPath(_options.Folder);
        var resolved = Path.GetFullPath(Path.Combine(root, path));

        return resolved.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            ? resolved
            : throw new ArgumentException("The path leads out of the folder of the backups.", nameof(path));
    }

    private static FileStreamOptions CreateOptions()
    {
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
            Options = FileOptions.Asynchronous,
        };

        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        return options;
    }

    private static void CreateFolder(string folder)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(folder);
        }
        else
        {
            Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    private void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(exception, "A part of a backup that is not complete couldn't be deleted. It is not read, and is deleted later.");
        }
    }
}
