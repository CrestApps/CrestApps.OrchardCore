namespace CrestApps.OrchardCore.PaymentAuthorizations.Models;

/// <summary>
/// The state of a payment authorization. Only <see cref="Active"/> allows a charge, and nothing leaves
/// <see cref="Revoked"/>, <see cref="Expired"/> or <see cref="Cancelled"/>.
/// </summary>
public enum PaymentAuthorizationStatus
{
    /// <summary>
    /// Waiting for the payer to sign.
    /// </summary>
    Pending = 0,

    /// <summary>
    /// Signed and in force.
    /// </summary>
    Active = 1,

    /// <summary>
    /// Ended by the payer or by staff.
    /// </summary>
    Revoked = 2,

    /// <summary>
    /// Past its last day.
    /// </summary>
    Expired = 3,

    /// <summary>
    /// Never granted: the payer declined, or it was withdrawn before they signed.
    /// </summary>
    Cancelled = 4,
}
