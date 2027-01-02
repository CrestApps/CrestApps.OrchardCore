using System.Net.Http.Headers;
using CrestApps.OrchardCore.ContentTransfer.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace CrestApps.OrchardCore.ContentTransfer.Services;

/// <summary>
/// Handles chunked and whole-file uploads for content transfer bulk imports.
/// Unlike the shared media chunk upload service, this service uses the content transfer specific
/// upload limits so large imports can be supported without changing the global media settings.
/// Each request is bounded to a single chunk while the assembled file is validated against the
/// configured maximum file size.
/// </summary>
public interface IContentTransferChunkFileUploadService
{
    /// <summary>
    /// Processes an import upload request. When the request carries a content range header the file is
    /// streamed to a temporary file in chunks; otherwise the request is treated as a single whole-file
    /// upload.
    /// </summary>
    /// <param name="request">The current HTTP request containing the uploaded file or chunk.</param>
    /// <param name="chunkAsync">Invoked when an intermediate chunk has been stored and more chunks are expected.</param>
    /// <param name="completedAsync">Invoked once the whole file is available, receiving the assembled file or files.</param>
    /// <param name="invalidAsync">Invoked when the request is rejected, receiving the reason for the rejection.</param>
    /// <returns>The action result produced by the matching callback.</returns>
    Task<IActionResult> ProcessRequestAsync(
        HttpRequest request,
        Func<Guid, IFormFile, ContentRangeHeaderValue, Task<IActionResult>> chunkAsync,
        Func<IEnumerable<IFormFile>, Task<IActionResult>> completedAsync,
        Func<ContentTransferUploadError, Task<IActionResult>> invalidAsync);

    /// <summary>
    /// Gets how much of a file has arrived, so an upload that was interrupted goes on from there. What arrived is kept
    /// for <see cref="ContentImportOptions.TemporaryFileLifetime"/> after the last chunk.
    /// </summary>
    /// <param name="uploadId">The id of the upload, which every chunk of it is sent with.</param>
    /// <param name="fileName">The name of the file, as the chunks give it.</param>
    /// <param name="fieldName">The name of the form field the file is sent in.</param>
    /// <returns>The number of bytes, or zero when nothing of the file is kept.</returns>
    long GetReceivedLength(Guid uploadId, string fileName, string fieldName);

    /// <summary>
    /// Removes temporary chunk files for this tenant that are older than the configured lifetime.
    /// </summary>
    void PurgeTempDirectory();
}
