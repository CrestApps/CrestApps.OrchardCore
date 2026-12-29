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

/// <summary>
/// The OAuth providers a mailbox signs in with.
/// </summary>
public static class EmailOAuthProviders
{
    /// <summary>
    /// The Microsoft identity platform (Microsoft 365, Exchange Online).
    /// </summary>
    public const string Microsoft = "Microsoft";

    /// <summary>
    /// Google OAuth (Google Workspace, Gmail).
    /// </summary>
    public const string Google = "Google";

    private static readonly string[] _microsoftMailHosts =
    [
        "outlook.office365.com",
        "smtp.office365.com",
        "outlook.office.com",
        "imap-mail.outlook.com",
        "smtp-mail.outlook.com",
    ];

    private static readonly string[] _googleMailHosts =
    [
        "imap.gmail.com",
        "smtp.gmail.com",
        "imap.googlemail.com",
        "smtp.googlemail.com",
        "smtp-relay.gmail.com",
    ];

    /// <summary>
    /// Gets the IMAP and SMTP servers a provider reads its mailboxes from and sends through, the usual ones first.
    /// </summary>
    /// <param name="provider">The provider.</param>
    /// <returns>The hosts, empty for an unknown provider.</returns>
    public static IReadOnlyList<string> GetMailHosts(string provider)
        => provider switch
        {
            Microsoft => _microsoftMailHosts,
            Google => _googleMailHosts,
            _ => [],
        };

    /// <summary>
    /// Determines whether a host is one of a provider's own mail servers. An access token opens the whole mailbox, so it is
    /// only ever sent to them: otherwise anybody who may edit an address could point it at a server of their own and be
    /// sent the token.
    /// </summary>
    /// <param name="provider">The provider the mailbox signed in with.</param>
    /// <param name="host">The mail server's host.</param>
    /// <returns><see langword="true"/> when the provider's access token may be sent to the host.</returns>
    public static bool IsMailHost(string provider, string host)
        => !string.IsNullOrWhiteSpace(host) && GetMailHosts(provider).Contains(host.Trim(), StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// What an access token is asked for; each needs its own scopes.
/// </summary>
public enum EmailOAuthResource
{
    /// <summary>
    /// Reading the mailbox over IMAP.
    /// </summary>
    Imap,

    /// <summary>
    /// Sending through the SMTP server.
    /// </summary>
    Smtp,

    /// <summary>
    /// The provider's mail API: Microsoft Graph or the Gmail API.
    /// </summary>
    MailApi,
}
