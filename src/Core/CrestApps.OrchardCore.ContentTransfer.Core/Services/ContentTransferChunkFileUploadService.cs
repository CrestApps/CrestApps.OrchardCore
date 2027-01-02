using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.ContentTransfer.Models;
using CrestApps.OrchardCore.ContentTransfer.Telemetry;
using CrestApps.OrchardCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Shell;
using OrchardCore.FileStorage;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ContentTransfer.Services;

public sealed class ContentTransferChunkFileUploadService : IContentTransferChunkFileUploadService
{
    private const string UploadIdFormKey = "__chunkedFileUploadId";
    private const string TempFolderName = "CrestAppsContentTransferUploads";
    private const string ChunkResultStored = "stored";
    private const string ChunkResultCompleted = "completed";
    private const string ChunkResultRejected = "rejected";

    private readonly IClock _clock;
    private readonly ILogger _logger;
    private readonly IOptions<ContentImportOptions> _options;
    private readonly ITempDirectoryProvider _tempDirectoryProvider;
    private readonly string _tempFileNamePrefix;

    public ContentTransferChunkFileUploadService(
        ShellSettings shellSettings,
        IClock clock,
        ILogger<ContentTransferChunkFileUploadService> logger,
        IOptions<ContentImportOptions> options,
        ITempDirectoryProvider tempDirectoryProvider)
    {
        _clock = clock;
        _logger = logger;
        _options = options;
        _tempDirectoryProvider = tempDirectoryProvider;
        _tempFileNamePrefix = shellSettings.Name + "_";
    }

    public async Task<IActionResult> ProcessRequestAsync(
        HttpRequest request,
        Func<Guid, IFormFile, ContentRangeHeaderValue, Task<IActionResult>> chunkAsync,
        Func<IEnumerable<IFormFile>, Task<IActionResult>> completedAsync,
        Func<ContentTransferUploadError, Task<IActionResult>> invalidAsync)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(chunkAsync);
        ArgumentNullException.ThrowIfNull(completedAsync);
        ArgumentNullException.ThrowIfNull(invalidAsync);

        var options = _options.Value;
        var contentRange = request.Headers.ContentRange;

        if (options.MaxUploadChunkSize <= 0 || contentRange.Count == 0 || !request.Form.TryGetValue(UploadIdFormKey, out var uploadIdValue))
        {
            return await completedAsync(request.Form.Files);
        }

        if (request.Form.Files.Count != 1
            || !ContentRangeHeaderValue.TryParse(contentRange, out var range)
            || !Guid.TryParse(uploadIdValue, out var uploadId)
            || !range.HasLength
            || !range.HasRange)
        {
            RecordChunk(ChunkResultRejected);

            return await invalidAsync(ContentTransferUploadError.InvalidRequest);
        }

        if (options.MaxUploadFileSize > 0 && range.Length > options.MaxUploadFileSize)
        {
            RecordChunk(ChunkResultRejected);

            return await invalidAsync(ContentTransferUploadError.MaxFileSizeExceeded);
        }

        var chunkSize = range.To.Value - range.From.Value + 1;

        if (chunkSize > options.MaxUploadChunkSize)
        {
            RecordChunk(ChunkResultRejected);

            return await invalidAsync(ContentTransferUploadError.MaxChunkSizeExceeded);
        }

        var formFile = request.Form.Files[0];

        // The bytes sent must be the range declared, inside the declared length: a chunk larger than its range would
        // reach temporary storage past the chunk limit, and a shorter one would complete a short file.
        if (chunkSize <= 0 || formFile.Length != chunkSize || range.To.Value >= range.Length.Value)
        {
            RecordChunk(ChunkResultRejected);

            return await invalidAsync(ContentTransferUploadError.InvalidRequest);
        }

        long assembledLength;

        await using (var fileStream = GetOrCreateTemporaryFile(uploadId, formFile))
        {
            // Chunks arrive in order (a chunk may be sent again). A chunk that starts past what was received would make the
            // file system allocate the gap, which is how a declared size used to take disk space before any byte came.
            if (range.From.Value > fileStream.Length)
            {
                RecordChunk(ChunkResultRejected);

                return await invalidAsync(ContentTransferUploadError.InvalidRequest);
            }

            fileStream.Seek(range.From.Value, SeekOrigin.Begin);

            if (!await CopyChunkAsync(formFile, fileStream, chunkSize, request.HttpContext.RequestAborted))
            {
                RecordChunk(ChunkResultRejected);

                return await invalidAsync(ContentTransferUploadError.InvalidRequest);
            }

            assembledLength = fileStream.Length;
        }

        var isLastChunk = range.To.Value + 1 >= range.Length.Value;

        // The upload is complete only when the file assembled is the length declared.
        if (isLastChunk && assembledLength != range.Length.Value)
        {
            DeleteTemporaryFile(GetTempFilePath(uploadId, formFile.FileName, formFile.Name));
            RecordChunk(ChunkResultRejected);

            return await invalidAsync(ContentTransferUploadError.InvalidRequest);
        }

        RecordChunk(isLastChunk ? ChunkResultCompleted : ChunkResultStored);
        ContentTransferDiagnostics.Record(ContentTransferDiagnostics.UploadChunkSize, chunkSize);

        return isLastChunk
            ? await CompleteUploadAsync(uploadId, formFile, completedAsync)
            : await chunkAsync(uploadId, formFile, range);
    }

    /// <inheritdoc/>
    public long GetReceivedLength(Guid uploadId, string fileName, string fieldName)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileName);
        ArgumentException.ThrowIfNullOrEmpty(fieldName);

        var file = new FileInfo(GetTempFilePath(uploadId, fileName, fieldName));

        return file.Exists ? file.Length : 0;
    }

    public void PurgeTempDirectory()
    {
        var tempFolderPath = GetTempFolderPath();
        var lifetime = _options.Value.TemporaryFileLifetime;

        if (lifetime <= TimeSpan.Zero || !Directory.Exists(tempFolderPath))
        {
            return;
        }

        var staleFiles = Directory.GetFiles(tempFolderPath, _tempFileNamePrefix + "*")
            .Select(filePath => new FileInfo(filePath))
            .Where(fileInfo => fileInfo.LastWriteTimeUtc + lifetime < _clock.UtcNow);

        foreach (var fileInfo in staleFiles)
        {
            if (!DeleteTemporaryFile(fileInfo.FullName))
            {
                break;
            }
        }
    }

    private async Task<IActionResult> CompleteUploadAsync(
        Guid uploadId,
        IFormFile formFile,
        Func<IEnumerable<IFormFile>, Task<IActionResult>> completedAsync)
    {
        try
        {
            using var chunkedFormFile = GetTemporaryFileForRead(uploadId, formFile);

            return await completedAsync([chunkedFormFile]);
        }
        finally
        {
            DeleteTemporaryFile(GetTempFilePath(uploadId, formFile.FileName, formFile.Name));
        }
    }

    // Copies exactly the chunk's declared size, never reading past it. Returns false when the chunk had fewer or more bytes.
    private static async Task<bool> CopyChunkAsync(IFormFile formFile, FileStream target, long chunkSize, CancellationToken cancellationToken)
    {
        await using var source = formFile.OpenReadStream();
        var buffer = new byte[(int)Math.Min(chunkSize + 1, 81920)];
        var remaining = chunkSize;

        while (remaining > 0)
        {
            var read = await source.ReadAsync(buffer.AsMemory(0, (int)Math.Min(remaining, buffer.Length)), cancellationToken);

            if (read == 0)
            {
                return false;
            }

            await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            remaining -= read;
        }

        return await source.ReadAsync(buffer.AsMemory(0, 1), cancellationToken) == 0;
    }

    private static void RecordChunk(string result)
    {
        ContentTransferDiagnostics.Add(ContentTransferDiagnostics.UploadChunks, 1, CrestAppsOrchardCoreTelemetry.ResultTag, result);
    }

    private bool DeleteTemporaryFile(string tempFilePath)
    {
        try
        {
            File.Delete(tempFilePath);

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "An error occurred while deleting the temporary content transfer upload file '{TempFilePath}'.", tempFilePath);
        }

        return false;
    }

    private FileStream GetOrCreateTemporaryFile(Guid uploadId, IFormFile formFile)
    {
        var tempFolderPath = GetTempFolderPath();

        if (!Directory.Exists(tempFolderPath))
        {
            Directory.CreateDirectory(tempFolderPath);
        }

        var tempFilePath = GetTempFilePath(uploadId, formFile.FileName, formFile.Name);

        if (File.Exists(tempFilePath))
        {
            return File.Open(tempFilePath, FileMode.Open, FileAccess.ReadWrite);
        }

        return CreateTemporaryFile(tempFilePath);
    }

    private ChunkedFormFile GetTemporaryFileForRead(Guid uploadId, IFormFile formFile)
        => new(File.OpenRead(GetTempFilePath(uploadId, formFile.FileName, formFile.Name)))
        {
            ContentType = formFile.ContentType,
            ContentDisposition = formFile.ContentDisposition,
            Headers = formFile.Headers,
            Name = formFile.Name,
            FileName = formFile.FileName,
        };

    private string GetTempFolderPath()
        => Path.Combine(_tempDirectoryProvider.GetRootDirectory(), TempFolderName);

    private string GetTempFilePath(Guid uploadId, string fileName, string fieldName)
        => Path.Combine(GetTempFolderPath(), _tempFileNamePrefix + CalculateHash(uploadId.ToString("N"), fileName, fieldName));

    private static FileStream CreateTemporaryFile(string tempPath)
    {
        // The file grows as chunks arrive; it is never sized up front from the length the client declares.
        var fileStream = File.Create(tempPath);
        new FileInfo(tempPath).Attributes |= FileAttributes.Temporary;

        return fileStream;
    }

    private static string CalculateHash(params string[] parts)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('|', parts)));

        return Convert.ToHexString(bytes);
    }

    private sealed class ChunkedFormFile : IFormFile, IDisposable
    {
        private readonly Stream _stream;
        private bool _disposed;

        public ChunkedFormFile(Stream stream)
        {
            _stream = stream;
        }

        public string ContentType { get; set; }

        public string ContentDisposition { get; set; }

        public IHeaderDictionary Headers { get; set; }

        public long Length => _stream.Length;

        public string Name { get; set; }

        public string FileName { get; set; }

        public void CopyTo(Stream target)
            => _stream.CopyTo(target);

        public Task CopyToAsync(Stream target, CancellationToken cancellationToken = default)
            => _stream.CopyToAsync(target, cancellationToken);

        public Stream OpenReadStream()
            => _stream;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _stream?.Dispose();
        }
    }
}
