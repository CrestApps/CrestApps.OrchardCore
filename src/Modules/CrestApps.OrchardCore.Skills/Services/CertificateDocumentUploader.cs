using CrestApps.OrchardCore.Attachments.Models;
using CrestApps.OrchardCore.Attachments.Services;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.Skills.Services;

/// <summary>
/// Stores an uploaded copy of a certificate as a private attachment of the certificate, under the site's attachment
/// policy. The certificate editor and the holder's own certificates page both attach copies through it.
/// </summary>
public sealed class CertificateDocumentUploader
{
    private readonly IAttachmentService _attachmentService;
    private readonly IOptions<AttachmentOptions> _attachmentOptions;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="CertificateDocumentUploader"/> class.
    /// </summary>
    /// <param name="attachmentService">The attachment service.</param>
    /// <param name="attachmentOptions">The upload policy of attachments.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public CertificateDocumentUploader(
        IAttachmentService attachmentService,
        IOptions<AttachmentOptions> attachmentOptions,
        IStringLocalizer<CertificateDocumentUploader> stringLocalizer)
    {
        _attachmentService = attachmentService;
        _attachmentOptions = attachmentOptions;
        S = stringLocalizer;
    }

    /// <summary>
    /// Attaches a copy to a certificate. The attachment is part of the request's changes: discard it with
    /// <see cref="IAttachmentService.DiscardUncommittedAsync"/> when the certificate isn't saved.
    /// </summary>
    /// <param name="file">The uploaded file.</param>
    /// <param name="recordId">The certificate's id; a new certificate gets its id before its copy is attached.</param>
    /// <param name="userId">The user who uploads it, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The new attachment's id, or why the file was refused.</returns>
    public async Task<(string AttachmentId, IReadOnlyList<string> Errors)> AttachAsync(IFormFile file, string recordId, string userId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentException.ThrowIfNullOrEmpty(recordId);

        var limits = _attachmentOptions.Value;

        // Refused before the file is read into memory.
        if (file.Length > limits.MaxFileBytes)
        {
            return (null, [S["{0} is larger than {1} MB.", file.FileName, limits.MaxFileBytes / (1024 * 1024)]]);
        }

        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, cancellationToken);

        var result = await _attachmentService.AddAsync(
        [
            new AttachmentUpload
            {
                Owner = CertificateDocuments.OwnerOf(recordId),
                FileName = Path.GetFileName(file.FileName),
                DeclaredContentType = file.ContentType,
                Content = buffer.ToArray(),
                UploadedBy = string.IsNullOrEmpty(userId) ? default : new PartyRef(PartyKinds.User, userId),
            },
        ], cancellationToken);

        return result.Succeeded
            ? (result.Attachments[0].ItemId, [])
            : (null, result.Errors);
    }
}
