using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using CrestApps.OrchardCore.SiteBackups.Core.Encryption;
using CrestApps.OrchardCore.SiteBackups.Core.Stores;
using CrestApps.OrchardCore.SiteBackups.Models;
using CrestApps.OrchardCore.SiteBackups.Services;

namespace CrestApps.OrchardCore.SiteBackups.Core.Services;

/// <summary>
/// Finds the backups in the store and takes them apart. What it writes was compared with the manifest, so a backup that
/// was changed or cut off is refused.
/// </summary>
public sealed class SiteBackupReader
{
    private readonly ISiteBackupStore _store;
    private readonly SiteBackupCipher _cipher;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteBackupReader"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="cipher">Decrypts the parts.</param>
    public SiteBackupReader(ISiteBackupStore store, SiteBackupCipher cipher)
    {
        _store = store;
        _cipher = cipher;
    }

    internal static JsonSerializerOptions ManifestOptions { get; } = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Lists the backups of a site that are complete, newest first.
    /// </summary>
    /// <param name="siteId">The site.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The backups.</returns>
    public async Task<IReadOnlyList<SiteBackupLocation>> ListAsync(string siteId, CancellationToken cancellationToken = default)
    {
        var backups = new List<SiteBackupLocation>();

        await foreach (var path in _store.ListAsync(SiteBackupPaths.GetManifests(siteId), cancellationToken))
        {
            if (SiteBackupPaths.TryReadManifest(path, out var backupId, out var takenUtc))
            {
                backups.Add(new SiteBackupLocation(backupId, takenUtc, path));
            }
        }

        return [.. backups.OrderByDescending(backup => backup.TakenUtc).ThenByDescending(backup => backup.BackupId, StringComparer.Ordinal)];
    }

    /// <summary>
    /// Reads what the newest backup of a site holds.
    /// </summary>
    /// <param name="siteId">The site.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The manifest, or <see langword="null"/> when there is no backup.</returns>
    public async Task<SiteBackupManifest> ReadNewestManifestAsync(string siteId, CancellationToken cancellationToken = default)
        => await ListAsync(siteId, cancellationToken) is [var newest, ..]
            ? await ReadManifestAsync(siteId, newest, cancellationToken)
            : null;

    /// <summary>
    /// Reads what a backup holds.
    /// </summary>
    /// <param name="siteId">The site.</param>
    /// <param name="backupId">The backup.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The manifest.</returns>
    /// <exception cref="SiteBackupException">The backup isn't there or can't be read.</exception>
    public async Task<SiteBackupManifest> ReadManifestAsync(string siteId, string backupId, CancellationToken cancellationToken = default)
    {
        var backup = (await ListAsync(siteId, cancellationToken)).FirstOrDefault(backup => backup.BackupId == backupId)
            ?? throw new SiteBackupException(SiteBackupErrors.BackupNotFound);

        return await ReadManifestAsync(siteId, backup, cancellationToken);
    }

    /// <summary>
    /// Reads what a backup holds.
    /// </summary>
    /// <param name="siteId">The site.</param>
    /// <param name="backup">The backup.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The manifest.</returns>
    /// <exception cref="SiteBackupException">The backup isn't there or can't be read.</exception>
    public async Task<SiteBackupManifest> ReadManifestAsync(string siteId, SiteBackupLocation backup, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(backup);

        SiteBackupManifest manifest;

        try
        {
            await using var content = await OpenAsync(backup.Path, isCompressed: true, cancellationToken);
            manifest = await JsonSerializer.DeserializeAsync<SiteBackupManifest>(content, ManifestOptions, cancellationToken);
        }
        catch (Exception exception) when (exception is JsonException or InvalidDataException)
        {
            throw new SiteBackupException(SiteBackupErrors.BackupDamaged, "The manifest can't be read.", exception);
        }

        // The manifest of another site or backup that was put in its place is sealed as well as the right one.
        if (manifest is null || manifest.SiteId != siteId || manifest.BackupId != backup.BackupId || manifest.Database?.File is null)
        {
            throw new SiteBackupException(SiteBackupErrors.BackupDamaged, "The manifest belongs to another backup.");
        }

        return manifest.Version <= SiteBackupManifest.CurrentVersion
            ? manifest
            : throw new SiteBackupException(SiteBackupErrors.BackupDamaged, "The backup was written by a newer version of the application.");
    }

    /// <summary>
    /// Writes the copy of the database to a file.
    /// </summary>
    /// <param name="manifest">What the backup holds.</param>
    /// <param name="filePath">The file, which doesn't exist yet.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task that ends when the file is complete.</returns>
    /// <exception cref="SiteBackupException">It is missing, or isn't what the manifest says.</exception>
    public Task ExtractDatabaseAsync(SiteBackupManifest manifest, string filePath, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentException.ThrowIfNullOrEmpty(filePath);

        return ExtractAsync(manifest.SiteId, manifest.Database.File, filePath, cancellationToken);
    }

    /// <summary>
    /// Writes the files of a site to a folder.
    /// </summary>
    /// <param name="manifest">What the backup holds.</param>
    /// <param name="folder">The folder.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task that ends when every file is complete.</returns>
    /// <exception cref="SiteBackupException">A file is missing, or isn't what the manifest says.</exception>
    public async Task ExtractFilesAsync(SiteBackupManifest manifest, string folder, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentException.ThrowIfNullOrEmpty(folder);

        var root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

        foreach (var file in manifest.Files)
        {
            var target = Path.GetFullPath(Path.Combine(root, file.Path));

            if (!target.StartsWith(root, StringComparison.Ordinal))
            {
                throw new SiteBackupException(SiteBackupErrors.BackupDamaged, "A path leads out of the folder of the site.");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target));
            await ExtractAsync(manifest.SiteId, file, target, cancellationToken);
            File.SetLastWriteTimeUtc(target, file.ModifiedUtc);
        }
    }

    private async Task ExtractAsync(string siteId, SiteBackupFile file, string target, CancellationToken cancellationToken)
    {
        try
        {
            await using var content = await OpenAsync(SiteBackupPaths.GetContent(siteId, file.Blob), file.IsCompressed, cancellationToken);
            await using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[SiteBackupCipher.ChunkSize];
            int count;

            while ((count = await content.ReadAsync(buffer, cancellationToken)) > 0)
            {
                hash.AppendData(buffer.AsSpan(0, count));
                await output.WriteAsync(buffer.AsMemory(0, count), cancellationToken);
            }

            if (output.Length != file.Size || Convert.ToHexStringLower(hash.GetHashAndReset()) != file.Hash)
            {
                throw new SiteBackupException(SiteBackupErrors.BackupDamaged, "A file isn't what the manifest says.");
            }
        }
        catch (InvalidDataException exception)
        {
            throw new SiteBackupException(SiteBackupErrors.BackupDamaged, "A file can't be read.", exception);
        }
        catch (IOException exception)
        {
            throw new SiteBackupException(
                DiskErrors.IsFull(exception) ? SiteBackupErrors.DiskFull : SiteBackupErrors.FolderUnavailable,
                "A file of the backup couldn't be written.",
                exception);
        }
    }

    private async Task<Stream> OpenAsync(string path, bool isCompressed, CancellationToken cancellationToken)
    {
        var part = await _store.OpenReadAsync(path, cancellationToken)
            ?? throw new SiteBackupException(SiteBackupErrors.BackupDamaged, "A part of the backup is gone.");

        try
        {
            var content = await _cipher.DecryptAsync(part, cancellationToken);

            return isCompressed
                ? new GZipStream(content, CompressionMode.Decompress)
                : content;
        }
        catch
        {
            await part.DisposeAsync();

            throw;
        }
    }
}
