namespace CrestApps.OrchardCore.Skills.Models;

/// <summary>
/// The state of one person's certificate.
/// </summary>
public enum CertificationStatus
{
    /// <summary>
    /// Entered but not checked yet; it doesn't count.
    /// </summary>
    Pending,

    /// <summary>
    /// Checked; it counts until it expires.
    /// </summary>
    Valid,

    /// <summary>
    /// Past its expiry date.
    /// </summary>
    Expired,

    /// <summary>
    /// Withdrawn before it expired.
    /// </summary>
    Revoked,

    /// <summary>
    /// Turned down when it was checked, with a reason the holder is told; it never counts. The holder adds the
    /// certificate again to have it checked again.
    /// </summary>
    Rejected,
}
