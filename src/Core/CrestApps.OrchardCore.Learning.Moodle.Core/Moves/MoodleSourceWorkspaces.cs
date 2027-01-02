using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.SitePackages;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Shell;
using OrchardCore.FileStorage;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// The extracted backups of the sources on this computer. They are extracted again when they are not there, such as on
/// another server, and deleted when nothing read them for a while.
/// </summary>
public sealed class MoodleSourceWorkspaces : IDisposable
{
    private const string FolderName = "CrestAppsMoodleMoves";
    private const string ReadyFileName = ".ready";

    private readonly MoodleSourceFiles _files;
    private readonly MoodlePackagePreparer _packages;
    private readonly ITempDirectoryProvider _tempDirectories;
    private readonly IOptions<MoodleMoveOptions> _options;
    private readonly MoodleBackupLimits _limits;
    private readonly string _tenantName;
    private readonly IClock _clock;
    private readonly ILogger _logger;
    private readonly SemaphoreSlim _extracting = new(1, 1);

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleSourceWorkspaces"/> class.
    /// </summary>
    /// <param name="files">Where the backups are stored.</param>
    /// <param name="packages">Extracts the packages of whole sites.</param>
    /// <param name="tempDirectories">Says where files may be extracted.</param>
    /// <param name="limits">The limits of a backup.</param>
    /// <param name="options">The options.</param>
    /// <param name="shellSettings">The site.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    public MoodleSourceWorkspaces(
        MoodleSourceFiles files,
        MoodlePackagePreparer packages,
        ITempDirectoryProvider tempDirectories,
        MoodleBackupLimits limits,
        IOptions<MoodleMoveOptions> options,
        ShellSettings shellSettings,
        IClock clock,
        ILogger<MoodleSourceWorkspaces> logger)
    {
        _files = files;
        _packages = packages;
        _tempDirectories = tempDirectories;
        _limits = limits;
        _options = options;
        _tenantName = shellSettings.Name;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>
    /// Opens the backups of a source.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The records, or why they can't be read.</returns>
    public Task<MoodleRecordSourceResult> OpenAsync(MoodleSource source, CancellationToken cancellationToken = default)
        => OpenAsync(source, _options.Value.PreparationWait, cancellationToken);

    /// <summary>
    /// Opens the records of a source, and extracts first what isn't extracted on this server.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="wait">How long to wait for a package that is extracted.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The records, or why they can't be read, such as <see cref="MoodleSourceErrors.Preparing"/>.</returns>
    public async Task<MoodleRecordSourceResult> OpenAsync(MoodleSource source, TimeSpan wait, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);

        if (source.GetPackage() is { } package)
        {
            return await OpenPackageAsync(source, package, wait, cancellationToken);
        }

        var folders = new List<string>();

        foreach (var file in source.Files)
        {
            var folder = GetFolder(source.ItemId, file.Id);

            if (!IsReady(folder))
            {
                await using var archive = await _files.OpenAsync(file.StorageKey, cancellationToken);

                if (archive is null)
                {
                    return new MoodleRecordSourceResult { Error = MoodleBackupErrors.NoBackupFile, ErrorDetail = file.Name };
                }

                if (await ExtractAsync(source.ItemId, file.Id, archive, cancellationToken) is { } refused)
                {
                    return new MoodleRecordSourceResult { Error = refused.Error, ErrorDetail = refused.ErrorDetail };
                }
            }

            Touch(folder);
            folders.Add(folder);
        }

        return MoodleBackupRecordSource.Open(folders, _limits);
    }

    /// <summary>
    /// Extracts a backup that was just uploaded, before it is stored.
    /// </summary>
    /// <param name="sourceId">The source.</param>
    /// <param name="fileId">The id the backup will have.</param>
    /// <param name="archive">The backup, readable from its start.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Why it was refused, or <see langword="null"/>.</returns>
    public async Task<MoodleBackupReadResult> ExtractAsync(string sourceId, string fileId, Stream archive, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(archive);

        var folder = GetFolder(sourceId, fileId);

        await _extracting.WaitAsync(cancellationToken);

        try
        {
            if (IsReady(folder))
            {
                return null;
            }

            // What a stopped extraction left is incomplete.
            Delete(folder);
            Directory.CreateDirectory(folder);

            // The extraction is synchronous work on files, which would hold the request's thread.
            var refused = await Task.Run(() => MoodleBackupArchive.Extract(archive, folder, _limits, cancellationToken), cancellationToken);

            if (refused is not null)
            {
                Delete(folder);

                return refused;
            }

            await File.WriteAllTextAsync(Path.Combine(folder, ReadyFileName), string.Empty, cancellationToken);

            return null;
        }
        finally
        {
            _extracting.Release();
        }
    }

    /// <summary>
    /// Reads what an extracted backup says of itself.
    /// </summary>
    /// <param name="sourceId">The source.</param>
    /// <param name="fileId">The backup.</param>
    /// <returns>The backup alone, as a source, or why it can't be read.</returns>
    public MoodleRecordSourceResult Inspect(string sourceId, string fileId)
        => MoodleBackupRecordSource.Open([GetFolder(sourceId, fileId)], _limits);

    /// <summary>
    /// Deletes what was extracted of a source, or of one of its backups.
    /// </summary>
    /// <param name="sourceId">The source.</param>
    /// <param name="fileId">The backup, or <see langword="null"/> for all of them.</param>
    public void Remove(string sourceId, string fileId = null)
        => Delete(fileId is null ? Path.Combine(GetRoot(), Safe(sourceId)) : GetFolder(sourceId, fileId));

    /// <summary>
    /// Begins to extract the package a run would read, when this server doesn't have it yet.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Why it can't be read yet, which is <see cref="MoodleSourceErrors.Preparing"/> while the work goes on, or <see langword="null"/>.</returns>
    public async Task<(string Error, string Detail)> PrepareAsync(MoodleSource source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);

        return source.GetPackage() is { } package
            ? (await PrepareAsync(source, package, TimeSpan.Zero, cancellationToken)).Refused
            : default;
    }

    /// <summary>
    /// Deletes the extracted backups nothing read for a while.
    /// </summary>
    public void Purge()
    {
        var root = GetRoot();

        if (!Directory.Exists(root))
        {
            return;
        }

        var before = _clock.UtcNow - _options.Value.WorkspaceLifetime;

        foreach (var folder in Directory.GetDirectories(root).SelectMany(Directory.GetDirectories))
        {
            if (Directory.GetLastWriteTimeUtc(folder) < before && !_packages.IsPreparing(folder))
            {
                Delete(folder);
            }
        }
    }

    /// <inheritdoc/>
    public void Dispose()
        => _extracting.Dispose();

    private async Task<MoodleRecordSourceResult> OpenPackageAsync(MoodleSource source, MoodleSourcePackage package, TimeSpan wait, CancellationToken cancellationToken)
    {
        var (refused, folders) = await PrepareAsync(source, package, wait, cancellationToken);

        if (refused.Error is not null)
        {
            return new MoodleRecordSourceResult { Error = refused.Error, ErrorDetail = refused.Detail };
        }

        await using var stored = await _files.OpenAsync(package.ManifestKey, cancellationToken);

        return stored is null || (await SitePackageReader.ReadManifestAsync(stored, cancellationToken)).Manifest is not { } manifest
            ? new MoodleRecordSourceResult { Error = SitePackageErrors.NotAManifest }
            : MoodleSitePackageRecordSource.Open(manifest, folders[0], folders[1..], _limits);
    }

    // The folder of the package, and those of the earlier ones that have files it only names.
    private async Task<((string Error, string Detail) Refused, List<string> Folders)> PrepareAsync(MoodleSource source, MoodleSourcePackage package, TimeSpan wait, CancellationToken cancellationToken)
    {
        var folders = new List<string>();

        foreach (var id in package.BasedOn.Prepend(package.Id).Distinct(StringComparer.Ordinal))
        {
            if (source.Packages.FirstOrDefault(other => other.Id == id) is not { } needed || !needed.IsUsable())
            {
                return ((SitePackageErrors.EarlierPackageMissing, id), folders);
            }

            var folder = GetFolder(source.ItemId, id);

            if (needed != package && !IsReady(folder))
            {
                folder = GetFolder(source.ItemId, id + "-files");
            }

            if (!IsReady(folder) && await _packages.PrepareAsync(needed, folder, filesOnly: needed != package, wait, MarkReady, cancellationToken) is { Error: not null } refused)
            {
                return (refused, folders);
            }

            Touch(folder);
            folders.Add(folder);
        }

        return (default, folders);
    }

    private static bool IsReady(string folder)
        => File.Exists(Path.Combine(folder, ReadyFileName));

    private static void MarkReady(string folder)
        => File.WriteAllText(Path.Combine(folder, ReadyFileName), string.Empty);

    private string GetRoot()
        => Path.Combine(_tempDirectories.GetRootDirectory(), FolderName, Safe(_tenantName));

    private string GetFolder(string sourceId, string fileId)
        => Path.Combine(GetRoot(), Safe(sourceId), Safe(fileId));

    private void Touch(string folder)
    {
        try
        {
            Directory.SetLastWriteTimeUtc(folder, _clock.UtcNow);
        }
        catch (IOException exception)
        {
            _logger.LogDebug(exception, "The time of an extracted Moodle backup could not be set.");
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
            _logger.LogWarning(exception, "The folder of an extracted Moodle backup could not be deleted.");
        }
    }

    private static string Safe(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);

        return name.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_')
            ? name
            : Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(name)))[..32];
    }
}
