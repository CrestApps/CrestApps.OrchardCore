namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth;

/// <summary>
/// Whether an address's OAuth sign-in works.
/// </summary>
public enum EmailOAuthStatus
{
    /// <summary>
    /// Nobody signed in yet.
    /// </summary>
    NotConnected = 0,

    /// <summary>
    /// The mailbox consented. A refresh token that stopped working since (consent revoked, password changed, token
    /// expired) is recorded on the mailbox state, and every source and the sending that need it are off until someone
    /// signs in again.
    /// </summary>
    Connected = 1,
}
