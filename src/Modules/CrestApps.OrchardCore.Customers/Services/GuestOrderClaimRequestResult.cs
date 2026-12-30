namespace CrestApps.OrchardCore.Customers.Services;

/// <summary>
/// What asking for a guest-order claim link did (see <see cref="GuestOrderClaimLinks.RequestAsync"/>).
/// </summary>
public enum GuestOrderClaimRequestResult
{
    /// <summary>
    /// The request was taken. The link was e-mailed when guest orders were placed with the address; the answer is the
    /// same when none were, so it never tells whether the address's owner bought here.
    /// </summary>
    Requested,

    /// <summary>
    /// The user's address is proved already, so its guest orders are in the account. Nothing was sent.
    /// </summary>
    AlreadyConfirmed,

    /// <summary>
    /// Too many links were asked for, by this user or from this network. Nothing was sent.
    /// </summary>
    TooManyRequests,

    /// <summary>
    /// The site can't send e-mail. Nothing was sent.
    /// </summary>
    EmailUnavailable,
}
