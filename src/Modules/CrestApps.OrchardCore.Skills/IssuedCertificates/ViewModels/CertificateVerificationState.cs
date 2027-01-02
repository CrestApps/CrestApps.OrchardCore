namespace CrestApps.OrchardCore.Skills.IssuedCertificates.ViewModels;

/// <summary>
/// What the public page says about a certificate.
/// </summary>
public enum CertificateVerificationState
{
    /// <summary>
    /// It counts today.
    /// </summary>
    Valid,

    /// <summary>
    /// Its last day has passed.
    /// </summary>
    Expired,

    /// <summary>
    /// It was withdrawn.
    /// </summary>
    Revoked,

    /// <summary>
    /// It doesn't count yet.
    /// </summary>
    NotYetValid,
}
