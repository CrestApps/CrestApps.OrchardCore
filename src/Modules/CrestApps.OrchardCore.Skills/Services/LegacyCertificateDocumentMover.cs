using CrestApps.Core.Support;
using CrestApps.OrchardCore.Attachments.Models;
using CrestApps.OrchardCore.Attachments.Services;
using CrestApps.OrchardCore.Skills.Core.Indexes;
using CrestApps.OrchardCore.Skills.Core.Services;
using CrestApps.OrchardCore.Skills.Models;
using Microsoft.Extensions.Logging;
using OrchardCore.Media;
using YesSql;

namespace CrestApps.OrchardCore.Skills.Services;

/// <summary>
/// Moves the copies of certificates that older versions kept as public media library files into private attachments of
/// their certificates, then deletes the public files. Each certificate is committed on its own before its public file is
/// deleted, so a failure never loses a copy: a certificate whose file can't be read or is refused by the attachment
/// policy keeps its path, and its editor asks for the file again.
/// </summary>
internal sealed class LegacyCertificateDocumentMover
{
    private readonly ISession _session;
    private readonly CertificationRecordStore _store;
    private readonly IAttachmentService _attachmentService;
    private readonly IEnumerable<IMediaFileStore> _mediaFileStores;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="LegacyCertificateDocumentMover"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="store">The certificate store.</param>
    /// <param name="attachmentService">The attachment service.</param>
    /// <param name="mediaFileStores">The media library, when the Media feature is on.</param>
    /// <param name="logger">The logger.</param>
    public LegacyCertificateDocumentMover(
        ISession session,
        CertificationRecordStore store,
        IAttachmentService attachmentService,
        IEnumerable<IMediaFileStore> mediaFileStores,
        ILogger<LegacyCertificateDocumentMover> logger)
    {
        _session = session;
        _store = store;
        _attachmentService = attachmentService;
        _mediaFileStores = mediaFileStores;
        _logger = logger;
    }

    /// <summary>
    /// Moves every copy that is still a media library file.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many certificates had their copy moved.</returns>
    public async Task<int> MoveAsync(CancellationToken cancellationToken = default)
    {
        var ids = (await _session.QueryIndex<CertificationRecordIndex>(collection: SkillsConstants.CollectionName).ListAsync(cancellationToken))
            .Select(index => index.ItemId)
            .ToList();

        var movedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var keptPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var mediaFileStore = _mediaFileStores.FirstOrDefault();
        var moved = 0;

        foreach (var id in ids)
        {
            // Loaded one at a time after each commit, so every certificate is saved from a tracked copy.
            var record = await _store.FindByIdAsync(id, cancellationToken);
#pragma warning disable CS0618 // The media library path is read here only to move the file.
            var path = record?.DocumentPath;
#pragma warning restore CS0618

            if (string.IsNullOrWhiteSpace(path))
            {
                continue;
            }

            if (mediaFileStore is null || !string.IsNullOrEmpty(record.DocumentId) || !await TryMoveAsync(record, path, mediaFileStore, cancellationToken))
            {
                keptPaths.Add(path);

                continue;
            }

            movedPaths.Add(path);
            moved++;
        }

        if (mediaFileStore is null && keptPaths.Count > 0)
        {
            _logger.LogWarning("{Count} certificates keep a copy in the media library because the Media feature is off. Enable it to move them into private attachments, or attach each copy again on its certificate.", keptPaths.Count);
        }

        // A public file is deleted once every certificate that named it has its private copy.
        foreach (var path in movedPaths.Where(path => !keptPaths.Contains(path)))
        {
            try
            {
                await mediaFileStore.TryDeleteFileAsync(path);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "The public copy of a certificate at '{Path}' was moved into a private attachment but could not be deleted from the media library. Delete it by hand.", path.SanitizeLogValue());
            }
        }

        return moved;
    }

    private async Task<bool> TryMoveAsync(CertificationRecord record, string path, IMediaFileStore mediaFileStore, CancellationToken cancellationToken)
    {
        string attachmentId = null;

        try
        {
            var file = await mediaFileStore.GetFileInfoAsync(path);

            if (file is null || file.IsDirectory)
            {
                _logger.LogWarning("The copy of certificate '{CertificateId}' at '{Path}' is not in the media library. Attach the copy again on the certificate.", record.ItemId, path.SanitizeLogValue());

                return false;
            }

            using var buffer = new MemoryStream();

            await using (var stream = await mediaFileStore.GetFileStreamAsync(file))
            {
                await stream.CopyToAsync(buffer, cancellationToken);
            }

            var result = await _attachmentService.AddAsync(
            [
                new AttachmentUpload
                {
                    Owner = CertificateDocuments.OwnerOf(record.ItemId),
                    FileName = file.Name,
                    Content = buffer.ToArray(),
                },
            ], cancellationToken);

            if (!result.Succeeded)
            {
                _logger.LogWarning("The copy of certificate '{CertificateId}' at '{Path}' was not moved into a private attachment: {Errors}", record.ItemId, path.SanitizeLogValue(), string.Join(" ", result.Errors));

                return false;
            }

            attachmentId = result.Attachments[0].ItemId;
            record.DocumentId = attachmentId;
#pragma warning disable CS0618 // The path is cleared once the file is a private attachment.
            record.DocumentPath = null;
#pragma warning restore CS0618

            await _store.UpdateAsync(record, cancellationToken);
            await _session.SaveChangesAsync(cancellationToken);

            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (attachmentId is not null)
            {
                await _attachmentService.DiscardUncommittedAsync(attachmentId, CancellationToken.None);
            }

            _logger.LogError(ex, "The copy of certificate '{CertificateId}' at '{Path}' could not be moved into a private attachment.", record.ItemId, path.SanitizeLogValue());

            return false;
        }
    }
}
