using CrestApps.OrchardCore.Skills.Models;

namespace CrestApps.OrchardCore.Skills.IssuedCertificates.ViewModels;

/// <summary>
/// The public page that checks a certificate.
/// </summary>
public class CertificateVerificationViewModel
{
    /// <summary>
    /// Gets or sets the code somebody looked for.
    /// </summary>
    public string Code { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether no certificate has the code.
    /// </summary>
    public bool NotFound { get; set; }

    /// <summary>
    /// Gets or sets the certificates with the code. Only a code of another system may be on more than one.
    /// </summary>
    public IReadOnlyList<CertificateVerificationResult> Results { get; set; } = [];

    /// <summary>
    /// Gets what the page says about a certificate.
    /// </summary>
    /// <param name="record">The certificate.</param>
    /// <param name="today">The day on the site.</param>
    /// <returns>The state.</returns>
    public static CertificateVerificationState GetState(CertificationRecord record, DateOnly today)
    {
        if (record.Status == CertificationStatus.Revoked)
        {
            return CertificateVerificationState.Revoked;
        }

        if (record.Status == CertificationStatus.Expired || (record.ExpiresOn is { } expiresOn && expiresOn < today))
        {
            return CertificateVerificationState.Expired;
        }

        if (record.IssuedOn is { } issuedOn && issuedOn > today)
        {
            return CertificateVerificationState.NotYetValid;
        }

        return record.Status == CertificationStatus.Valid ? CertificateVerificationState.Valid : CertificateVerificationState.NotYetValid;
    }
}
