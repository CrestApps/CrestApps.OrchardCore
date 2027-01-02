namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth;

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
