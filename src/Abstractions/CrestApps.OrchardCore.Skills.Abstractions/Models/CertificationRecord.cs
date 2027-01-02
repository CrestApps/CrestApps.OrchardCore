using System.Text.Json.Serialization;
using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Skills.Models;

/// <summary>
/// One person's certificate: which certification, when it was issued, when it expires and whether it was checked.
/// </summary>
public sealed class CertificationRecord : CatalogItem
{
    /// <summary>
    /// Gets or sets what kind of record holds the certificate.
    /// </summary>
    [JsonConverter(typeof(SkillSubjectKindJsonConverter))]
    public string SubjectKind { get; set; }

    /// <summary>
    /// Gets or sets the user id or worker id that holds the certificate.
    /// </summary>
    public string SubjectId { get; set; }

    /// <summary>
    /// Gets or sets the person's name when the record was saved, so lists can show it without loading the person.
    /// </summary>
    public string SubjectName { get; set; }

    /// <summary>
    /// Gets or sets the certification.
    /// </summary>
    public string CertificationId { get; set; }

    /// <summary>
    /// Gets or sets the certificate's number.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets the day it was issued.
    /// </summary>
    public DateOnly? IssuedOn { get; set; }

    /// <summary>
    /// Gets or sets the last day it is valid, or <see langword="null"/> when it never expires.
    /// </summary>
    public DateOnly? ExpiresOn { get; set; }

    /// <summary>
    /// Gets or sets what earned an issued certificate, such as <c>Learning.CertificationPath</c>; <see langword="null"/>
    /// for a certificate recorded by hand.
    /// </summary>
    public string Source { get; set; }

    /// <summary>
    /// Gets or sets the id, within <see cref="Source"/>, of what earned the certificate. One certificate is issued per
    /// certification, source and source id.
    /// </summary>
    public string SourceId { get; set; }

    /// <summary>
    /// Gets or sets a short summary of the evidence, written by the issuer, such as the course and exam passed.
    /// </summary>
    public string Evidence { get; set; }

    /// <summary>
    /// Gets or sets the random code that proves an issued certificate on the public verification page, or
    /// <see langword="null"/> for a certificate recorded by hand.
    /// </summary>
    public string VerificationCode { get; set; }

    /// <summary>
    /// Gets or sets the code another system gave the certificate, up to
    /// <see cref="SkillsConstants.ExternalCodeLength"/> characters. The public verification page finds it, so a code that
    /// is already printed on a certificate keeps working. Set only by <see cref="Services.ICertificateImporter"/>.
    /// </summary>
    public string ExternalCode { get; set; }

    /// <summary>
    /// Gets or sets who issued the certificate, when it was not this site. It is shown in place of the issuer of the
    /// certification.
    /// </summary>
    public string ExternalIssuer { get; set; }

    /// <summary>
    /// Gets or sets the certificate this one renews.
    /// </summary>
    public string PreviousRecordId { get; set; }

    /// <summary>
    /// Gets or sets the certificate that renews this one. The daily check sends no reminder for a renewed certificate.
    /// </summary>
    public string RenewedByRecordId { get; set; }

    /// <summary>
    /// Gets or sets why the certificate was revoked.
    /// </summary>
    public string RevokedReason { get; set; }

    /// <summary>
    /// Gets or sets who revoked the certificate.
    /// </summary>
    public string RevokedBy { get; set; }

    /// <summary>
    /// Gets or sets when the certificate was revoked.
    /// </summary>
    public DateTime? RevokedUtc { get; set; }

    /// <summary>
    /// Gets or sets whether the holder added the certificate themself, from their own certificates page, rather than
    /// someone who records certificates.
    /// </summary>
    public bool SubmittedByHolder { get; set; }

    /// <summary>
    /// Gets or sets why the certificate was turned down when it was checked. The holder is told.
    /// </summary>
    public string RejectedReason { get; set; }

    /// <summary>
    /// Gets or sets who turned the certificate down.
    /// </summary>
    public string RejectedBy { get; set; }

    /// <summary>
    /// Gets or sets when the certificate was turned down.
    /// </summary>
    public DateTime? RejectedUtc { get; set; }

    /// <summary>
    /// Gets or sets the id of the attachment that holds a copy of the certificate. The file is an attachment owned by
    /// the record (<see cref="SkillsConstants.CertificateDocumentOwnerKind"/>): checked by its bytes, scanned, kept
    /// encrypted and served only to the holder and to people who may view certificates.
    /// </summary>
    public string DocumentId { get; set; }

    /// <summary>
    /// Gets or sets the media library path of a copy of the certificate, from before copies were kept private. An
    /// upgrade moves the file into <see cref="DocumentId"/> and clears it; a path stays only when the file could not be
    /// moved, and it no longer counts as the copy a certification requires.
    /// </summary>
    [Obsolete("A copy of the certificate is a private attachment named by DocumentId. This path is only read to move older copies.")]
    public string DocumentPath { get; set; }

    /// <summary>
    /// Gets or sets the record's state.
    /// </summary>
    public CertificationStatus Status { get; set; }

    /// <summary>
    /// Gets or sets who checked it.
    /// </summary>
    public string VerifiedBy { get; set; }

    /// <summary>
    /// Gets or sets the UTC time it was checked.
    /// </summary>
    public DateTime? VerifiedUtc { get; set; }

    /// <summary>
    /// Gets or sets a note about the record.
    /// </summary>
    public string Notes { get; set; }

    /// <summary>
    /// Gets or sets the days-before-expiry reminders already raised for <see cref="RemindersExpiresOn"/>, so each is
    /// raised once.
    /// </summary>
    public IList<int> RemindersRaised { get; set; } = [];

    /// <summary>
    /// Gets or sets the expiry date <see cref="RemindersRaised"/> belongs to. When the certificate is renewed and its
    /// expiry date moves, the reminders start again.
    /// </summary>
    public DateOnly? RemindersExpiresOn { get; set; }

    /// <summary>
    /// Gets or sets the UTC time the record was created.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets the UTC time the record was last changed.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }

    /// <summary>
    /// Gets the subject that holds the certificate.
    /// </summary>
    public SkillSubject Subject => new(SubjectKind, SubjectId);

    /// <summary>
    /// Gets whether the certificate counts on a day: it was checked, it was issued by then and it hasn't expired.
    /// </summary>
    /// <param name="date">The day.</param>
    /// <returns><see langword="true"/> when it counts.</returns>
    public bool IsValidOn(DateOnly date)
    {
        return Status == CertificationStatus.Valid
            && (IssuedOn is null || IssuedOn <= date)
            && (ExpiresOn is null || ExpiresOn >= date);
    }
}
