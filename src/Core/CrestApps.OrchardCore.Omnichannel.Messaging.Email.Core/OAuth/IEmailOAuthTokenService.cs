using CrestApps.OrchardCore.Omnichannel.Core.Models;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth;

/// <summary>
/// Signs email addresses in to their mailboxes with the OAuth 2.0 authorization code flow and hands out access tokens to
/// the IMAP reader, the SMTP transport and the push sources. Refresh tokens are kept in Orchard Core Secrets; access
/// tokens only in memory. A refresh token that stops working turns the address's sign-in off and tells its administrators.
/// </summary>
public interface IEmailOAuthTokenService
{
    /// <summary>
    /// Builds the address the person signs in at, with PKCE.
    /// </summary>
    /// <param name="connection">The address's OAuth settings.</param>
    /// <param name="redirectUri">The site's callback address, as registered with the provider.</param>
    /// <param name="state">The value the callback must bring back.</param>
    /// <param name="codeVerifier">The PKCE verifier, kept by the caller until the callback.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The address, or <see langword="null"/> when the provider or the app registration is not set.</returns>
    Task<string> CreateAuthorizationUrlAsync(EmailOAuthConnection connection, string redirectUri, string state, string codeVerifier, CancellationToken cancellationToken = default);

    /// <summary>
    /// Redeems the code the provider sent back: keeps the refresh token in Orchard Core Secrets and records the mailbox on
    /// the address's settings (the caller saves the address).
    /// </summary>
    /// <param name="address">The address.</param>
    /// <param name="code">The authorization code.</param>
    /// <param name="codeVerifier">The PKCE verifier.</param>
    /// <param name="redirectUri">The callback address the code was sent to.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Whether the address is signed in, and an error to show when it is not.</returns>
    Task<EmailOAuthSignInResult> RedeemCodeAsync(OmnichannelChannelEndpoint address, string code, string codeVerifier, string redirectUri, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets an access token for one use of the address's mailbox, refreshing it when the one in memory is about to expire.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <param name="resource">What the token is for.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The access token.</returns>
    /// <exception cref="EmailOAuthSignInException">The address is not signed in, or its sign-in stopped working.</exception>
    Task<string> GetAccessTokenAsync(OmnichannelChannelEndpoint address, EmailOAuthResource resource, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets an access token for one use of the mailbox an OAuth connection signed in, for a caller that has the address's
    /// settings but not the address, such as the sending transport.
    /// </summary>
    /// <param name="connection">The address's OAuth settings, with the address it was signed in for.</param>
    /// <param name="resource">What the token is for.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The access token.</returns>
    /// <exception cref="EmailOAuthSignInException">The address is not signed in, or its sign-in stopped working.</exception>
    Task<string> GetAccessTokenAsync(EmailOAuthConnection connection, EmailOAuthResource resource, CancellationToken cancellationToken = default);
}
