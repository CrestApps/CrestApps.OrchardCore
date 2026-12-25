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

/// <summary>
/// The outcome of a sign-in.
/// </summary>
/// <param name="Succeeded">Whether the address is signed in.</param>
/// <param name="Account">The mailbox that consented, as the provider reported it.</param>
/// <param name="Error">What went wrong, for the person, never with a token.</param>
public sealed record EmailOAuthSignInResult(bool Succeeded, string Account, string Error);

/// <summary>
/// Thrown when an address's OAuth sign-in cannot give an access token. The message never holds a token or a secret.
/// </summary>
public sealed class EmailOAuthSignInException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="EmailOAuthSignInException"/> class.
    /// </summary>
    public EmailOAuthSignInException()
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="EmailOAuthSignInException"/> class.
    /// </summary>
    /// <param name="message">What went wrong.</param>
    public EmailOAuthSignInException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="EmailOAuthSignInException"/> class.
    /// </summary>
    /// <param name="message">What went wrong.</param>
    /// <param name="innerException">The cause.</param>
    public EmailOAuthSignInException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>
    /// Gets a value indicating whether the sign-in is off for good until someone signs in again, rather than briefly
    /// failing.
    /// </summary>
    public bool IsDisabled { get; init; }
}

/// <summary>
/// The client id and secret of the app registered with an OAuth provider.
/// </summary>
/// <param name="ClientId">The client id.</param>
/// <param name="ClientSecret">The client secret.</param>
public sealed record EmailOAuthAppCredentials(string ClientId, string ClientSecret);

/// <summary>
/// Reads the app registration an address signs in with.
/// </summary>
public interface IEmailOAuthAppCredentialsSource
{
    /// <summary>
    /// Reads the client id and secret of an app registration.
    /// </summary>
    /// <param name="connectionId">The identifier of the Data Connection that holds them.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The credentials, or <see langword="null"/> when the connection is missing or has no client id.</returns>
    Task<EmailOAuthAppCredentials> GetAsync(string connectionId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Keeps the refresh tokens of the addresses' OAuth sign-ins.
/// </summary>
public interface IEmailOAuthRefreshTokenStore
{
    /// <summary>
    /// Reads a refresh token.
    /// </summary>
    /// <param name="secretName">The secret's name.</param>
    /// <returns>The token, or <see langword="null"/>.</returns>
    Task<string> GetAsync(string secretName);

    /// <summary>
    /// Keeps a refresh token.
    /// </summary>
    /// <param name="secretName">The secret's name.</param>
    /// <param name="refreshToken">The token.</param>
    /// <param name="description">What the secret is, shown in the secrets list.</param>
    /// <returns>A task.</returns>
    Task SaveAsync(string secretName, string refreshToken, string description);
}

/// <summary>
/// Tells the people who manage an address that its OAuth sign-in stopped working.
/// </summary>
public interface IEmailOAuthAlerts
{
    /// <summary>
    /// The sign-in of an address stopped working and its sources are off.
    /// </summary>
    /// <param name="addressId">The address's identifier.</param>
    /// <param name="reason">What the provider said, without any token.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task.</returns>
    Task SignInDisabledAsync(string addressId, string reason, CancellationToken cancellationToken = default);
}
