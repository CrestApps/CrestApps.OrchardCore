using System.IO.Compression;
using System.IO.Pipelines;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using CrestApps.OrchardCore.SiteBackups.Core.Encryption;
using CrestApps.OrchardCore.SiteBackups.Core.Stores;
using CrestApps.OrchardCore.SiteBackups.Models;
using CrestApps.OrchardCore.SiteBackups.Services;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.SiteBackups.Core.Services;

/// <summary>
/// Writes a backup: the database first, then the files it names, and the manifest last. Until the manifest is there, there
/// is no backup, whatever stopped the work.
/// </summary>
public sealed class SiteBackupWriter
{
    private const int BufferSize = 128 * 1024;
    private const int ReadAttempts = 3;
    private const string DatabasePath = "database";
    private const string DataProtectionFolder = "DataProtection-Keys/";

    private static readonly string _buildVersion = Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

    private readonly ISiteBackupStore _store;
    private readonly SiteBackupCipher _cipher;
    private readonly SiteBackupReader _reader;
    private readonly SiteBackupWorkFolders _workFolders;
    private readonly IEnumerable<ISiteBackupProvider> _providers;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteBackupWriter"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="cipher">Encrypts the parts.</param>
    /// <param name="reader">Reads the backup before this one.</param>
    /// <param name="workFolders">Makes the folder the site is copied to first.</param>
    /// <param name="providers">What copies each kind of database.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    public SiteBackupWriter(
        ISiteBackupStore store,
        SiteBackupCipher cipher,
        SiteBackupReader reader,
        SiteBackupWorkFolders workFolders,
        IEnumerable<ISiteBackupProvider> providers,
        IClock clock,
        ILogger<SiteBackupWriter> logger)
    {
        _store = store;
        _cipher = cipher;
        _reader = reader;
        _workFolders = workFolders;
        _providers = providers;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>
    /// Backs up a site.
    /// </summary>
    /// <param name="source">The site.</param>
    /// <param name="backupId">The identifier of the backup.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests. A backup that is canceled isn't there.</param>
    /// <returns>The backup.</returns>
    /// <exception cref="SiteBackupException">It can't be taken.</exception>
    public async Task<SiteBackupResult> WriteAsync(SiteBackupSource source, string backupId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrEmpty(backupId);

        if (_cipher.Error is { } error)
        {
            throw new SiteBackupException(error);
        }

        var provider = _providers.LastOrDefault(provider => string.Equals(provider.DatabaseProvider, source.Database?.Provider, StringComparison.OrdinalIgnoreCase))
            ?? throw new SiteBackupException(SiteBackupErrors.DatabaseNotSupported, $"Nothing here backs up '{source.Database?.Provider}'.");

        using var folder = _workFolders.Create(backupId);
        var stored = new StoredContents(source.SiteId);

        await foreach (var path in _store.ListAsync(SiteBackupPaths.GetContents(source.SiteId), cancellationToken))
        {
            stored.Blobs.Add(path[(path.LastIndexOf('/') + 1)..]);
        }

        var copy = await CopyDatabaseAsync(provider, source.Database, folder.Path, cancellationToken);
        var manifest = new SiteBackupManifest
        {
            BackupId = backupId,
            SiteId = source.SiteId,
            SiteName = source.Name,
            TenantName = source.TenantName,
            TakenUtc = copy.TakenUtc,
            BuildVersion = _buildVersion,
            Database = new SiteBackupDatabase
            {
                Provider = provider.DatabaseProvider,
                Format = copy.Format,
                ServerVersion = copy.ServerVersion,
                Schema = source.Database.Schema,
                TablePrefix = source.Database.TablePrefix,
                Rows = copy.Rows,
                File = await StoreAsync(stored, DatabasePath, new FileInfo(copy.FilePath), compress: !copy.IsCompressed, cancellationToken),
            },
            Settings = new Dictionary<string, string>(source.Settings, StringComparer.OrdinalIgnoreCase),
        };

        // A site can be larger than the free space here, and the copy of its database is no longer needed.
        File.Delete(copy.FilePath);

        await CopyFilesAsync(source, copy, manifest, stored, folder.Path, cancellationToken);

        manifest.HasDataProtectionKeys = manifest.Files.Exists(file => file.Path.StartsWith(DataProtectionFolder, StringComparison.Ordinal));
        manifest.CompletedUtc = _clock.UtcNow;
        stored.Size += await WriteManifestAsync(manifest, cancellationToken);

        return new SiteBackupResult(manifest, stored.Size);
    }

    private static async Task<SiteDatabaseCopy> CopyDatabaseAsync(ISiteBackupProvider provider, SiteDatabase database, string folder, CancellationToken cancellationToken)
    {
        var databaseFolder = Path.Combine(folder, DatabasePath);
        Directory.CreateDirectory(databaseFolder);

        return await provider.CopyAsync(database, databaseFolder, cancellationToken);
    }

    private async Task CopyFilesAsync(
        SiteBackupSource source,
        SiteDatabaseCopy copy,
        SiteBackupManifest manifest,
        StoredContents stored,
        string folder,
        CancellationToken cancellationToken)
    {
        var known = await GetKnownFilesAsync(source.SiteId, cancellationToken);
        var databaseFiles = copy.DatabaseFiles.Select(Path.GetFullPath).ToHashSet(StringComparer.Ordinal);
        var working = Path.Combine(folder, "file");

        foreach (var (path, file) in SiteFolderFiles.List(Path.GetFullPath(source.Folder), databaseFiles, manifest.MissingFiles))
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (known.TryGetValue(path, out var before) && IsUnchanged(before, file) && IsStored(before, stored))
            {
                manifest.Files.Add(before);

                continue;
            }

            if (await TryCopyAsync(file, working, cancellationToken))
            {
                manifest.Files.Add(await StoreAsync(stored, path, new FileInfo(working), compress: false, cancellationToken, file));
            }
            else
            {
                manifest.MissingFiles.Add(path);
            }
        }
    }

    // Reading every file of every site each day would cost more than all the rest of a backup.
    private async Task<Dictionary<string, SiteBackupFile>> GetKnownFilesAsync(string siteId, CancellationToken cancellationToken)
    {
        try
        {
            return await _reader.ReadNewestManifestAsync(siteId, cancellationToken) is { } newest
                ? newest.Files.ToDictionary(file => file.Path, StringComparer.Ordinal)
                : [];
        }
        catch (SiteBackupException exception)
        {
            _logger.LogWarning(exception, "The backup before this one of the site '{SiteId}' couldn't be read, so every file is read again.", siteId);

            return [];
        }
    }

    // Content under an older key is stored again under the current one, so the older key can be thrown away some day.
    private bool IsStored(SiteBackupFile file, StoredContents stored)
        => stored.Blobs.Contains(file.Blob) && file.Blob == _cipher.NameContent(stored.SiteId, file.Hash, file.IsCompressed);

    private static bool IsUnchanged(SiteBackupFile before, FileInfo file)
    {
        try
        {
            return file.Exists && before.Size == file.Length && before.ModifiedUtc == file.LastWriteTimeUtc;
        }
        catch (IOException)
        {
            return false;
        }
    }

    // A file is copied before it is stored, so what is encrypted is what was hashed. One that changes meanwhile is copied
    // again.
    private async Task<bool> TryCopyAsync(FileInfo file, string working, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            FileStream input;

            try
            {
                file.Refresh();
                input = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return false;
            }

            var (size, modifiedUtc) = (file.Length, file.LastWriteTimeUtc);

            try
            {
                await using (input)
                {
                    await using var output = new FileStream(working, FileMode.Create, FileAccess.Write, FileShare.None, BufferSize, FileOptions.Asynchronous);
                    await input.CopyToAsync(output, cancellationToken);
                }

                file.Refresh();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                if (DiskErrors.IsFull(exception))
                {
                    throw new SiteBackupException(SiteBackupErrors.DiskFull, "A file couldn't be copied to the working folder.", exception);
                }

                _logger.LogWarning(exception, "A file of a site couldn't be read for its backup.");

                return false;
            }

            if (attempt == ReadAttempts || (file.Exists && file.Length == size && file.LastWriteTimeUtc == modifiedUtc))
            {
                return true;
            }
        }
    }

    private async Task<SiteBackupFile> StoreAsync(StoredContents stored, string path, FileInfo content, bool compress, CancellationToken cancellationToken, FileInfo original = null)
    {
        content.Refresh();

        var hash = await HashAsync(content.FullName, cancellationToken);
        var blob = _cipher.NameContent(stored.SiteId, hash, compress);

        if (stored.Blobs.Add(blob))
        {
            stored.Size += await _store.WriteAsync(SiteBackupPaths.GetContent(stored.SiteId, blob), async (output, token) =>
            {
                await using var input = OpenWorking(content.FullName);

                if (compress)
                {
                    await EncryptCompressedAsync(input, output, token);
                }
                else
                {
                    await _cipher.EncryptAsync(input, output, token);
                }
            }, cancellationToken);
        }

        return new SiteBackupFile
        {
            Path = path,
            Size = content.Length,
            ModifiedUtc = (original ?? content).LastWriteTimeUtc,
            Hash = hash,
            Blob = blob,
            IsCompressed = compress,
        };
    }

    private async Task EncryptCompressedAsync(FileStream input, Stream output, CancellationToken cancellationToken)
    {
        var pipe = new Pipe();
        var compressing = Task.Run(CompressAsync, CancellationToken.None);

        await using (var compressed = pipe.Reader.AsStream())
        {
            await _cipher.EncryptAsync(compressed, output, cancellationToken);
        }

        await compressing;

        async Task CompressAsync()
        {
            try
            {
                await using (var gzip = new GZipStream(pipe.Writer.AsStream(leaveOpen: true), CompressionLevel.Fastest))
                {
                    await input.CopyToAsync(gzip, cancellationToken);
                }

                await pipe.Writer.CompleteAsync();
            }
            catch (Exception exception)
            {
                // The reader of the pipe gets it, and with it the one who stores.
                await pipe.Writer.CompleteAsync(exception);
            }
        }
    }

    private async Task<long> WriteManifestAsync(SiteBackupManifest manifest, CancellationToken cancellationToken)
    {
        using var content = new MemoryStream();

        await using (var compressed = new GZipStream(content, CompressionLevel.Fastest, leaveOpen: true))
        {
            await JsonSerializer.SerializeAsync(compressed, manifest, SiteBackupReader.ManifestOptions, cancellationToken);
        }

        content.Position = 0;

        return await _store.WriteAsync(
            SiteBackupPaths.GetManifest(manifest.SiteId, manifest.BackupId, manifest.TakenUtc),
            (output, token) => _cipher.EncryptAsync(content, output, token),
            cancellationToken);
    }

    private static async Task<string> HashAsync(string file, CancellationToken cancellationToken)
    {
        await using var stream = OpenWorking(file);

        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken));
    }

    private static FileStream OpenWorking(string file)
        => new(file, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);

    // What the store has of the site, and how much this backup added.
    private sealed class StoredContents(string siteId)
    {
        public string SiteId { get; } = siteId;

        public HashSet<string> Blobs { get; } = new(StringComparer.Ordinal);

        public long Size { get; set; }
    }
}
