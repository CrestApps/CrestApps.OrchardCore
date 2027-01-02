using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;

namespace CrestApps.OrchardCore.Skills.IssuedCertificates.ViewModels;

/// <summary>
/// One certificate on the public page.
/// </summary>
public class CertificateVerificationResult
{
    /// <summary>
    /// Gets or sets the code as the certificate shows it.
    /// </summary>
    public string Code { get; set; }

    /// <summary>
    /// Gets or sets who holds it.
    /// </summary>
    public string HolderName { get; set; }

    /// <summary>
    /// Gets or sets what it certifies.
    /// </summary>
    public string CertificationName { get; set; }

    /// <summary>
    /// Gets or sets who issued it.
    /// </summary>
    public string Issuer { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether it was issued elsewhere and is only kept here.
    /// </summary>
    public bool IssuedElsewhere { get; set; }

    /// <summary>
    /// Gets or sets its number.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets the first day.
    /// </summary>
    public DateOnly? IssuedOn { get; set; }

    /// <summary>
    /// Gets or sets the last day.
    /// </summary>
    public DateOnly? ExpiresOn { get; set; }

    /// <summary>
    /// Gets or sets the day it was withdrawn.
    /// </summary>
    public DateOnly? RevokedOn { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a newer one took its place.
    /// </summary>
    public bool Renewed { get; set; }

    /// <summary>
    /// Gets or sets the state.
    /// </summary>
    public CertificateVerificationState State { get; set; }

    /// <summary>
    /// Describes a certificate.
    /// </summary>
    /// <param name="record">The certificate.</param>
    /// <param name="certification">What it certifies, or <see langword="null"/>.</param>
    /// <param name="today">The day on the site.</param>
    /// <param name="revokedOn">The day it was withdrawn on the site's clock, or <see langword="null"/>.</param>
    /// <returns>The certificate for the page.</returns>
    public static CertificateVerificationResult Create(CertificationRecord record, Certification certification, DateOnly today, DateOnly? revokedOn)
    {
        ArgumentNullException.ThrowIfNull(record);

        var issuedElsewhere = !string.IsNullOrEmpty(record.ExternalIssuer);

        return new CertificateVerificationResult
        {
            Code = string.IsNullOrEmpty(record.VerificationCode) ? record.ExternalCode : CertificateVerificationCodes.Format(record.VerificationCode),
            HolderName = record.SubjectName,
            CertificationName = certification?.Name,
            Issuer = issuedElsewhere ? record.ExternalIssuer : certification?.Issuer,
            IssuedElsewhere = issuedElsewhere,
            Number = record.Number,
            IssuedOn = record.IssuedOn,
            ExpiresOn = record.ExpiresOn,
            State = CertificateVerificationViewModel.GetState(record, today),
            RevokedOn = revokedOn,
            Renewed = !string.IsNullOrEmpty(record.RenewedByRecordId),
        };
    }
}
