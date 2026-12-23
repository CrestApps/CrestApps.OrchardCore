namespace CrestApps.OrchardCore.Signatures.Models;

/// <summary>
/// Where a signature request stands.
/// </summary>
public enum SignatureRequestStatus
{
    /// <summary>
    /// The link was sent and the person has not answered yet.
    /// </summary>
    Pending = 0,

    /// <summary>
    /// The person signed.
    /// </summary>
    Signed = 1,

    /// <summary>
    /// The person declined to sign.
    /// </summary>
    Declined = 2,

    /// <summary>
    /// The link expired before the person answered.
    /// </summary>
    Expired = 3,

    /// <summary>
    /// The request was taken back before the person answered.
    /// </summary>
    Revoked = 4,
}
