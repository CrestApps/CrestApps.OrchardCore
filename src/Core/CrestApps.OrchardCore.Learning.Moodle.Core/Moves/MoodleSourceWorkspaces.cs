using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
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

    private readonly IContentTransferFileStore _files;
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
    /// <param name="tempDirectories">Says where files may be extracted.</param>
    /// <param name="limits">The limits of a backup.</param>
    /// <param name="options">The options.</param>
    /// <param name="shellSettings">The site.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    public MoodleSourceWorkspaces(
        IContentTransferFileStore files,
        ITempDirectoryProvider tempDirectories,
        MoodleBackupLimits limits,
        IOptions<MoodleMoveOptions> options,
        ShellSettings shellSettings,
        IClock clock,
        ILogger<MoodleSourceWorkspaces> logger)
    {
        _files = files;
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
    public async Task<MoodleBackupRecordSourceResult> OpenAsync(MoodleSource source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);

        var folders = new List<string>();

        foreach (var file in source.Files)
        {
            var folder = GetFolder(source.ItemId, file.Id);

            if (!File.Exists(Path.Combine(folder, ReadyFileName)))
            {
                await using var archive = await _files.GetFileStreamAsync(file.StoredPath);

                if (archive is null)
                {
                    return new MoodleBackupRecordSourceResult { Error = MoodleBackupErrors.NoBackupFile, ErrorDetail = file.Name };
                }

                if (await ExtractAsync(source.ItemId, file.Id, archive, cancellationToken) is { } refused)
                {
                    return new MoodleBackupRecordSourceResult { Error = refused.Error, ErrorDetail = refused.ErrorDetail };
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
            if (File.Exists(Path.Combine(folder, ReadyFileName)))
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
    public MoodleBackupRecordSourceResult Inspect(string sourceId, string fileId)
        => MoodleBackupRecordSource.Open([GetFolder(sourceId, fileId)], _limits);

    /// <summary>
    /// Deletes what was extracted of a source, or of one of its backups.
    /// </summary>
    /// <param name="sourceId">The source.</param>
    /// <param name="fileId">The backup, or <see langword="null"/> for all of them.</param>
    public void Remove(string sourceId, string fileId = null)
        => Delete(fileId is null ? Path.Combine(GetRoot(), Safe(sourceId)) : GetFolder(sourceId, fileId));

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
            if (Directory.GetLastWriteTimeUtc(folder) < before)
            {
                Delete(folder);
            }
        }
    }

    /// <inheritdoc/>
    public void Dispose()
        => _extracting.Dispose();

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
