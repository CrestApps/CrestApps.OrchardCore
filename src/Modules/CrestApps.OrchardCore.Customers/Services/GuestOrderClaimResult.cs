namespace CrestApps.OrchardCore.Customers.Services;

/// <summary>
/// What following a guest-order claim link did (see <see cref="GuestOrderClaims.ClaimAsync"/>).
/// </summary>
public enum GuestOrderClaimResult
{
    /// <summary>
    /// The link is not for the signed-in user as they are now: it is for another account, the account's address or
    /// security stamp changed since it was sent (a link that was used already is one), it expired, or it was altered.
    /// Nothing changed.
    /// </summary>
    InvalidLink,

    /// <summary>
    /// The user's address is proved already. Nothing changed.
    /// </summary>
    AlreadyConfirmed,

    /// <summary>
    /// The account has no password but signs in through an external login or a passkey, which a link can't keep: the
    /// user confirms on the "Confirm it's you" page instead, where they can keep the login. Nothing changed.
    /// </summary>
    UseConfirmationPage,

    /// <summary>
    /// The account has a password and none was typed. Nothing changed.
    /// </summary>
    PasswordRequired,

    /// <summary>
    /// The password typed isn't the account's. It counts toward the lockout. Nothing changed.
    /// </summary>
    WrongPassword,

    /// <summary>
    /// A login policy refuses the account now (Orchard Core's disabled, moderated or unconfirmed-address checks, Tenant
    /// Hierarchy's linked users, or another), so nothing changed and the browser isn't signed in again. The policy's
    /// answer is in <see cref="GuestOrderClaimOutcome.LoginRefusal"/>.
    /// </summary>
    LoginRefused,

    /// <summary>
    /// The proof could not be saved, and nothing of it was kept.
    /// </summary>
    Failed,

    /// <summary>
    /// The address is proved and the guest orders placed with it joined the account. The account's earlier sign-ins
    /// ended; the current browser was signed in again and the sign-in raised.
    /// </summary>
    Claimed,
}
