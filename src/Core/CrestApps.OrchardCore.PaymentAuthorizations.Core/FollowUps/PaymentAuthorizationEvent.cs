namespace CrestApps.OrchardCore.PaymentAuthorizations.Core.FollowUps;

/// <summary>
/// What happened to a payment authorization.
/// </summary>
public enum PaymentAuthorizationEvent
{
    /// <summary>
    /// The payer signed.
    /// </summary>
    Granted = 0,

    /// <summary>
    /// It was revoked.
    /// </summary>
    Revoked = 1,

    /// <summary>
    /// Its last day is over.
    /// </summary>
    Expired = 2,
}
