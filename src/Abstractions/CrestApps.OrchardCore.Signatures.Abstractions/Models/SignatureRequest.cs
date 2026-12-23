using CrestApps.Core.Models;
using CrestApps.OrchardCore.BusinessDocuments.Models;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Signatures.Models;

/// <summary>
/// A request for a person to sign a document of any record, sent as a signing link that works once, with no sign-in.
/// It keeps the exact text to sign and its SHA-256, who must sign, until when, and, once answered, the evidence of the
/// signature or the reason it was declined.
/// </summary>
public sealed class SignatureRequest : CatalogItem
{
    /// <summary>
    /// Gets or sets the record the document belongs to, such as an estimate or a waiver. Its timeline gets the history;
    /// the signed copy is kept on this request.
    /// </summary>
    public RecordRef Owner { get; set; }

    /// <summary>
    /// Gets or sets the title of the document.
    /// </summary>
    public string DocumentTitle { get; set; }

    /// <summary>
    /// Gets or sets the version of the document, as the owner's module names versions.
    /// </summary>
    public string DocumentVersion { get; set; }

    /// <summary>
    /// Gets or sets the exact text to sign. HTML when <see cref="DocumentIsHtml"/> is set, sanitized when the request is
    /// made.
    /// </summary>
    public string DocumentText { get; set; }

    /// <summary>
    /// Gets or sets whether <see cref="DocumentText"/> is HTML.
    /// </summary>
    public bool DocumentIsHtml { get; set; }

    /// <summary>
    /// Gets or sets the SHA-256 of <see cref="DocumentText"/>, as lowercase hexadecimal.
    /// </summary>
    public string DocumentSha256 { get; set; }

    /// <summary>
    /// Gets or sets the person asked to sign.
    /// </summary>
    public SignatureSigner Signer { get; set; } = new();

    /// <summary>
    /// Gets or sets the consent text shown above the signature, such as the agreement to sign electronically.
    /// </summary>
    public string ConsentText { get; set; }

    /// <summary>
    /// Gets or sets the version of <see cref="ConsentText"/>.
    /// </summary>
    public int ConsentTextVersion { get; set; }

    /// <summary>
    /// Gets or sets the ways the person may sign.
    /// </summary>
    public AssentMethod Methods { get; set; } = AssentMethod.All;

    /// <summary>
    /// Gets or sets a note to the signer, shown on the signing page and in the e-mail. It is not part of the document, so
    /// the SHA-256 doesn't cover it; the page and the certificate say so.
    /// </summary>
    public string Message { get; set; }

    /// <summary>
    /// Gets or sets where the request stands. A pending request past <see cref="ExpiresUtc"/> is expired; read it with
    /// <see cref="GetStatus"/>.
    /// </summary>
    public SignatureRequestStatus Status { get; set; }

    /// <summary>
    /// Gets or sets when the request was made, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the signing link stops working, in UTC.
    /// </summary>
    public DateTime ExpiresUtc { get; set; }

    /// <summary>
    /// Gets or sets how long each signing link works, when the request asked for its own time, or <see langword="null"/>
    /// for the site's. A new link works as long again.
    /// </summary>
    public TimeSpan? LinkLifetime { get; set; }

    /// <summary>
    /// Gets or sets the id of the user who made the request, when a user made it.
    /// </summary>
    public string RequestedByUserId { get; set; }

    /// <summary>
    /// Gets or sets the name of who made the request, such as a user or a workflow.
    /// </summary>
    public string RequestedByName { get; set; }

    /// <summary>
    /// Gets or sets the value only the current signing link holds. A new link replaces it, so an earlier link stops
    /// working.
    /// </summary>
    public string LinkNonce { get; set; }

    /// <summary>
    /// Gets or sets when the current signing link was made, in UTC.
    /// </summary>
    public DateTime? LinkCreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets the evidence of the signature, once signed.
    /// </summary>
    public AssentEvidence Evidence { get; set; }

    /// <summary>
    /// Gets or sets the id of the attachment of this request that holds the certificate of the signed document, once it
    /// is made. It is made right after the signature is saved, and made again later when that fails.
    /// </summary>
    public string CertificateAttachmentId { get; set; }

    /// <summary>
    /// Gets or sets the SHA-256 of the certificate file kept, as lowercase hexadecimal, so a file changed later is found.
    /// </summary>
    public string CertificateSha256 { get; set; }

    /// <summary>
    /// Gets or sets why no certificate can be made of the signed document, when its text can't be written as a PDF without
    /// losing a character. The signature and its evidence stay valid. It is cleared once the certificate is made.
    /// </summary>
    public BusinessDocumentPdfProblem CertificateProblem { get; set; }

    /// <summary>
    /// Gets or sets the first characters no installed font has, separated by spaces, with
    /// <see cref="CertificateProblem"/>.
    /// </summary>
    public string CertificateMissingCharacters { get; set; }

    /// <summary>
    /// Gets or sets when the request was answered, revoked or found expired, in UTC.
    /// </summary>
    public DateTime? ClosedUtc { get; set; }

    /// <summary>
    /// Gets or sets why the person declined, when they said.
    /// </summary>
    public string DeclineReason { get; set; }

    /// <summary>
    /// Gets or sets the id of the user who revoked the request.
    /// </summary>
    public string RevokedByUserId { get; set; }

    /// <summary>
    /// Gets or sets why the request was revoked.
    /// </summary>
    public string RevokeReason { get; set; }

    /// <summary>
    /// Gets whether a personal data erasure removed the text of the request, which only happens to one never signed.
    /// </summary>
    /// <returns><see langword="true"/> when it did.</returns>
    public bool IsErased()
        => Evidence is null && string.IsNullOrEmpty(DocumentText) && string.IsNullOrEmpty(DocumentSha256);

    /// <summary>
    /// Gets whether a signed copy can be offered: the document is signed, and its certificate is kept or nothing is known
    /// that stops it from being made. A page uses it to show or hide its download without rendering the certificate.
    /// </summary>
    /// <returns><see langword="true"/> when it can.</returns>
    public bool HasSignedCopy()
        => Evidence is not null
            && (CertificateProblem == BusinessDocumentPdfProblem.None || !string.IsNullOrEmpty(CertificateAttachmentId));

    /// <summary>
    /// Gets where the request stands at a time: a pending request past its expiry is expired.
    /// </summary>
    /// <param name="utcNow">The time, in UTC.</param>
    /// <returns>The status.</returns>
    public SignatureRequestStatus GetStatus(DateTime utcNow)
        => Status == SignatureRequestStatus.Pending && ExpiresUtc <= utcNow
            ? SignatureRequestStatus.Expired
            : Status;
}
