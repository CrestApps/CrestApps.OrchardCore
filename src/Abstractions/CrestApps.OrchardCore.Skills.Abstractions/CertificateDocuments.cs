using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Skills;

/// <summary>
/// Names the attachments that hold copies of certificates: each belongs to its certificate, as the record
/// <see cref="SkillsConstants.CertificateDocumentOwnerKind"/> with the certificate's id.
/// </summary>
public static class CertificateDocuments
{
    /// <summary>
    /// Gets the owner of the attachments of a certificate.
    /// </summary>
    /// <param name="certificateId">The certificate's id.</param>
    /// <returns>The owner.</returns>
    public static RecordRef OwnerOf(string certificateId)
    {
        return new RecordRef(SkillsConstants.CertificateDocumentOwnerKind, certificateId);
    }
}
