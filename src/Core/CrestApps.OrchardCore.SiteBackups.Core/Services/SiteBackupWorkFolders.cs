using System.Collections.Concurrent;
using CrestApps.OrchardCore.SiteBackups.Core.Stores;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.SiteBackups.Core.Services;

/// <summary>
/// Makes the folders a site is copied to before it is encrypted. Only the application's user can read them, and they are
/// deleted as soon as the backup ends, or when the next one begins after a process that was killed.
/// </summary>
public sealed class SiteBackupWorkFolders
{
    private const string DefaultFolder = "SiteBackupWork";

    private readonly ConcurrentDictionary<string, bool> _active = new(StringComparer.Ordinal);
    private readonly string _root;
    private readonly string _own;
    private readonly TimeSpan _abandonedAfter;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteBackupWorkFolders"/> class.
    /// </summary>
    /// <param name="options">The host's configuration.</param>
    /// <param name="shellOptions">Says where the application's data is.</param>
    /// <param name="shellSettings">The tenant that takes the backups.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    public SiteBackupWorkFolders(
        IOptions<SiteBackupsOptions> options,
        IOptions<ShellOptions> shellOptions,
        ShellSettings shellSettings,
        IClock clock,
        ILogger<SiteBackupWorkFolders> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(shellOptions);
        ArgumentNullException.ThrowIfNull(shellSettings);

        _root = Path.Combine(
            string.IsNullOrWhiteSpace(options.Value.WorkFolder)
                ? Path.Combine(shellOptions.Value.ShellsApplicationDataPath, DefaultFolder)
                : Path.GetFullPath(options.Value.WorkFolder),
            shellSettings.Name);
        _own = Path.Combine(_root, Environment.MachineName);
        _abandonedAfter = options.Value.TimeLimit + TimeSpan.FromDays(1);
        _clock = clock;
        _logger = logger;
    }

    /// <summary>
    /// Makes an empty folder for a backup or a restore.
    /// </summary>
    /// <param name="workId">The backup or the restore.</param>
    /// <returns>The folder, which is deleted when it is disposed.</returns>
    public SiteBackupWorkFolder Create(string workId)
    {
        var folder = Path.Combine(_own, SiteBackupPaths.Check(workId));

        _active[folder] = true;

        // What a process that was killed left of the same work is no use.
        Delete(folder);

        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(folder);
        }
        else
        {
            Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        return new SiteBackupWorkFolder(folder, path =>
        {
            Delete(path);
            _active.TryRemove(path, out _);
        });
    }

    /// <summary>
    /// Deletes what a process of this server left when it was killed, and what another server that is gone left long ago.
    /// What this process works in is left alone.
    /// </summary>
    public void Purge()
    {
        if (!Directory.Exists(_root))
        {
            return;
        }

        // Servers can share the folder of the application's data, so the work of another one is left alone.
        foreach (var folder in Directory.GetDirectories(_root).SelectMany(Directory.GetDirectories))
        {
            if (_active.ContainsKey(folder))
            {
                continue;
            }

            if (Path.GetDirectoryName(folder) == _own || Directory.GetLastWriteTimeUtc(folder) < _clock.UtcNow - _abandonedAfter)
            {
                Delete(folder);
            }
        }
    }

    private void Delete(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // It holds a site that isn't encrypted, so somebody has to know.
            _logger.LogError(exception, "The working folder of a site backup couldn't be deleted. It is tried again before the next backup.");
        }
    }
}
