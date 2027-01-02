namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth;

/// <summary>
/// How an email address signs in to its mailbox with OAuth 2.0 instead of a password: the provider, the app
/// registration (a Data Connection holding the client id and secret), and the mailbox that consented. The refresh token
/// is never kept here: it is a secret of Orchard Core Secrets, named <see cref="SecretName"/>.
/// </summary>
public sealed class EmailOAuthConnection
{
    /// <summary>
    /// Gets or sets the provider, one of <see cref="EmailOAuthProviders"/>; empty when the address signs in with passwords.
    /// </summary>
    public string Provider { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the Data Connection (an HTTP API connection with OAuth 2.0 authentication) that
    /// holds the app registration's client id and client secret.
    /// </summary>
    public string ConnectionId { get; set; }

    /// <summary>
    /// Gets or sets the Microsoft Entra tenant (its id or domain), or <c>organizations</c> for any work account. Not used
    /// by Google.
    /// </summary>
    public string TenantId { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the IMAP mailbox is read with the OAuth token (XOAUTH2) instead of a password.
    /// </summary>
    public bool UseForImap { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the SMTP server is signed in to with the OAuth token (XOAUTH2) instead of a
    /// password.
    /// </summary>
    public bool UseForSmtp { get; set; } = true;

    /// <summary>
    /// Gets or sets the mailbox that consented, as the provider reported it.
    /// </summary>
    public string Account { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the address that signed in, recorded with the sign-in so the sending transport,
    /// which only has the settings, finds the address's mailbox state.
    /// </summary>
    public string AddressId { get; set; }

    /// <summary>
    /// Gets or sets the name of the Orchard Core secret that holds the refresh token.
    /// </summary>
    public string SecretName { get; set; }

    /// <summary>
    /// Gets or sets whether the address is signed in.
    /// </summary>
    public EmailOAuthStatus Status { get; set; }

    /// <summary>
    /// Gets or sets when the mailbox consented.
    /// </summary>
    public DateTime? ConnectedUtc { get; set; }

    /// <summary>
    /// Gets a value indicating whether a provider and an app registration are set.
    /// </summary>
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Provider) && !string.IsNullOrWhiteSpace(ConnectionId);

    /// <summary>
    /// Gets a value indicating whether someone signed the address in. Whether the sign-in still works is kept apart, on the
    /// address's mailbox state (<c>EmailMailboxSyncState.OAuthDisabledUtc</c>), so a background read that finds it revoked
    /// never collides with someone editing the address.
    /// </summary>
    public bool IsConnected => IsConfigured && Status == EmailOAuthStatus.Connected;

    /// <summary>
    /// Makes the name of the secret that holds the refresh token of an address.
    /// </summary>
    /// <param name="addressId">The address's identifier.</param>
    /// <returns>The secret's name.</returns>
    public static string SecretNameFor(string addressId)
        => $"Email.OAuth.{addressId}";
}
