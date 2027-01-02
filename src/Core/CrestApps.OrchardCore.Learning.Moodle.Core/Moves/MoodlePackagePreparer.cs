using System.Collections.Concurrent;
using CrestApps.OrchardCore.Core.FileStorage;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Learning.Moodle.Core.SitePackages;
using CrestApps.OrchardCore.Learning.Moodle.SitePackages;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Extracts packages to the disk of this server, where their records are read. A large one takes many minutes, so it goes
/// on when the request that asked for it has ended, and everybody who asks meanwhile waits for the same work.
/// </summary>
public sealed class MoodlePackagePreparer : IAsyncDisposable, IDisposable
{
    internal const string PassphrasePurpose = "CrestApps.OrchardCore.Learning.Moodle.Move.Passphrase.v1";

    private readonly ConcurrentDictionary<string, Lazy<Task<(string Error, string Detail)>>> _work = new(StringComparer.Ordinal);
    private readonly CancellationTokenSource _stopping = new();
    private readonly SemaphoreSlim _extracting = new(1, 1);
    private readonly MoodleSourceFiles _files;
    private readonly MoodleServerPackages _serverPackages;
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly MoodleSitePackageLimits _limits;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodlePackagePreparer"/> class.
    /// </summary>
    /// <param name="files">The stored packages.</param>
    /// <param name="serverPackages">The packages in the folder of the server.</param>
    /// <param name="dataProtectionProvider">The data protection provider of the site.</param>
    /// <param name="options">The options of the move.</param>
    /// <param name="logger">The logger.</param>
    public MoodlePackagePreparer(
        MoodleSourceFiles files,
        MoodleServerPackages serverPackages,
        IDataProtectionProvider dataProtectionProvider,
        IOptions<MoodleMoveOptions> options,
        ILogger<MoodlePackagePreparer> logger)
    {
        ArgumentNullException.ThrowIfNull(options);

        _files = files;
        _serverPackages = serverPackages;
        _dataProtectionProvider = dataProtectionProvider;
        _limits = options.Value.PackageLimits;
        _logger = logger;
    }

    /// <summary>
    /// Extracts a package, or joins the work that is doing it.
    /// </summary>
    /// <param name="package">The package.</param>
    /// <param name="folder">The folder, which is complete only when this has succeeded.</param>
    /// <param name="filesOnly">Whether only its files are needed, as of a package that a later one is based on.</param>
    /// <param name="wait">How long to wait for it.</param>
    /// <param name="complete">What makes the folder known to be complete.</param>
    /// <param name="cancellationToken">A token to stop waiting; the work itself goes on.</param>
    /// <returns>Why it can't be read, which is <see cref="MoodleSourceErrors.Preparing"/> while it isn't done yet.</returns>
    public async Task<(string Error, string Detail)> PrepareAsync(
        MoodleSourcePackage package,
        string folder,
        bool filesOnly,
        TimeSpan wait,
        Action<string> complete,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentNullException.ThrowIfNull(complete);

        // The work leaves the request that started it, which may end long before.
        var work = _work.GetOrAdd(folder, _ => new Lazy<Task<(string, string)>>(() => RunAsync(package, folder, filesOnly, complete)));

        try
        {
            var result = await work.Value.WaitAsync(wait, cancellationToken);
            _work.TryRemove(KeyValuePair.Create(folder, work));

            return result;
        }
        catch (TimeoutException) when (!work.Value.IsCompleted)
        {
            return (MoodleSourceErrors.Preparing, null);
        }
        catch (OperationCanceledException) when (work.Value.IsCanceled)
        {
            // The site was reloaded meanwhile. Whoever asks next starts it again.
            _work.TryRemove(KeyValuePair.Create(folder, work));

            return (MoodleSourceErrors.Preparing, null);
        }
    }

    /// <summary>
    /// Gets whether a folder is being written.
    /// </summary>
    /// <param name="folder">The folder.</param>
    /// <returns><see langword="true"/> while the work goes on.</returns>
    public bool IsPreparing(string folder)
        => _work.TryGetValue(folder, out var work) && !work.Value.IsCompleted;

    /// <summary>
    /// Keeps the passphrase of a package, as this site's keys protect it.
    /// </summary>
    /// <param name="passphrase">The passphrase.</param>
    /// <returns>What is stored.</returns>
    public string Protect(string passphrase)
        => _dataProtectionProvider.ProtectSetting(PassphrasePurpose, passphrase);

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await _stopping.CancelAsync();

        // What is being written removes its own folder, so the site waits for it before it goes.
        await ((Task)Task.WhenAll(_work.Values.Select(work => work.Value))).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        Release();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _stopping.Cancel();
        Release();
    }

    private void Release()
    {
        _stopping.Dispose();
        _extracting.Dispose();
    }

    // Whatever goes wrong is told here, because nobody may be waiting for it any more.
    private async Task<(string Error, string Detail)> RunAsync(MoodleSourcePackage package, string folder, bool filesOnly, Action<string> complete)
    {
        var stopping = _stopping.Token;

        try
        {
            return await Task.Run(() => ExtractAsync(package, folder, filesOnly, complete, stopping), CancellationToken.None);
        }
        catch (Exception exception) when (!stopping.IsCancellationRequested)
        {
            _logger.LogError(exception, "The Moodle package '{PackageId}' could not be extracted.", package.Id);

            return (MoodleSourceErrors.PreparationFailed, null);
        }
    }

    private async Task<(string Error, string Detail)> ExtractAsync(MoodleSourcePackage package, string folder, bool filesOnly, Action<string> complete, CancellationToken cancellationToken)
    {
        // One at a time: two would only share the speed of the disk.
        await _extracting.WaitAsync(cancellationToken);

        var volumes = new List<Stream>();
        var isComplete = false;

        try
        {
            SitePackageManifest manifest;

            await using (var stored = await _files.OpenAsync(package.ManifestKey, cancellationToken))
            {
                if (stored is null)
                {
                    return (SitePackageErrors.NotAManifest, null);
                }

                manifest = (await SitePackageReader.ReadManifestAsync(stored, cancellationToken)).Manifest;
            }

            // What a stopped extraction left is incomplete.
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }

            Directory.CreateDirectory(folder);

            if (FindMissingRoom(manifest, folder) is { } room)
            {
                return (MoodleSourceErrors.NoRoom, FileSizeText.Format(room));
            }

            var key = manifest.Encryption is null ? null : SitePackageKey.Open(manifest.Encryption, _dataProtectionProvider.UnprotectSetting(PassphrasePurpose, package.ProtectedPassphrase));

            if (manifest.Encryption is not null && key is null)
            {
                return (SitePackageErrors.PassphraseWrong, null);
            }

            // The archive is read synchronously, so its volumes are opened before.
            foreach (var volume in package.Volumes)
            {
                if ((package.IsOnServer ? _serverPackages.Open(volume.Name) : await _files.OpenAsync(volume.StorageKey, cancellationToken)) is not { } stream)
                {
                    return (SitePackageErrors.VolumeMissing, volume.Name);
                }

                volumes.Add(stream);
            }

            var refused = MoodleSitePackageArchive.Extract(
                manifest,
                key,
                volume => volumes[package.Volumes.Index().First(item => item.Item.Name == volume.Name).Index],
                folder,
                _limits,
                filesOnly,
                cancellationToken);

            if (refused.Error is null)
            {
                complete(folder);
                isComplete = true;
            }

            return refused;
        }
        finally
        {
            foreach (var volume in volumes)
            {
                await volume.DisposeAsync();
            }

            if (!isComplete && Directory.Exists(folder))
            {
                // A part of it can take as much room as all of it, and is of no use.
                Directory.Delete(folder, recursive: true);
            }

            _extracting.Release();
        }
    }

    // What the content of the package takes at least. A disk that fills up would stop the whole server.
    private static long? FindMissingRoom(SitePackageManifest manifest, string folder)
    {
        var needed = Math.Max(manifest.Volumes.Sum(volume => volume.Size), manifest.Courses.Sum(course => course.Size) + manifest.Files.Size);

        return new DriveInfo(folder).AvailableFreeSpace < needed ? needed : null;
    }
}
