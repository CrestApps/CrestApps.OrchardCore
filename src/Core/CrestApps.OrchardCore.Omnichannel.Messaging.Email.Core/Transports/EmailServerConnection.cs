using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Services;
using MailKit;
using MailKit.Security;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Transports;

/// <summary>
/// Connects and signs a MailKit client in to a mail server described by <see cref="EmailServerSettings"/>, the same way
/// for the SMTP server an address sends through and the IMAP server its mailbox is read from.
/// </summary>
public static class EmailServerConnection
{
    /// <summary>
    /// The default SMTP submission port with STARTTLS.
    /// </summary>
    public const int SmtpSubmissionPort = 587;

    /// <summary>
    /// The default SMTP port with TLS from the start.
    /// </summary>
    public const int SmtpImplicitTlsPort = 465;

    /// <summary>
    /// The default IMAP port with STARTTLS.
    /// </summary>
    public const int ImapPort = 143;

    /// <summary>
    /// The default IMAP port with TLS from the start.
    /// </summary>
    public const int ImapImplicitTlsPort = 993;

    /// <summary>
    /// The longest a mail server is given to answer, in milliseconds.
    /// </summary>
    public const int TimeoutMilliseconds = 30_000;

    private const string SmtpProtocol = "smtp";

    private const string ImapProtocol = "imap";

    /// <summary>
    /// Maps the configured security onto MailKit's options.
    /// </summary>
    /// <param name="security">The configured security.</param>
    /// <returns>The MailKit socket options.</returns>
    public static SecureSocketOptions ToSocketOptions(EmailConnectionSecurity security)
        => security switch
        {
            EmailConnectionSecurity.SslOnConnect => SecureSocketOptions.SslOnConnect,
            EmailConnectionSecurity.StartTls => SecureSocketOptions.StartTls,
            EmailConnectionSecurity.None => SecureSocketOptions.None,
            _ => SecureSocketOptions.Auto,
        };

    /// <summary>
    /// Resolves the port to connect to: the configured one, or the protocol's default for the configured security.
    /// </summary>
    /// <param name="server">The server settings.</param>
    /// <param name="defaultPort">The protocol's default port.</param>
    /// <param name="implicitTlsPort">The protocol's implicit-TLS port.</param>
    /// <returns>The port.</returns>
    public static int ResolvePort(EmailServerSettings server, int defaultPort, int implicitTlsPort)
    {
        ArgumentNullException.ThrowIfNull(server);

        if (server.Port > 0)
        {
            return server.Port;
        }

        return server.Security == EmailConnectionSecurity.SslOnConnect
            ? implicitTlsPort
            : defaultPort;
    }

    /// <summary>
    /// Determines whether connection settings name the same account on the same server as the stored ones: the same host,
    /// port, security and user name.
    /// </summary>
    /// <remarks>
    /// A stored password is only ever sent to the account it was saved for. Otherwise anybody who may edit an address
    /// could point it at a server of their own, or turn its security off, and have the site send them the password.
    /// Ports are compared once resolved, so a port left at 0 and the default port typed out are the same port.
    /// </remarks>
    /// <param name="stored">The stored settings.</param>
    /// <param name="candidate">The settings as typed.</param>
    /// <param name="defaultPort">The protocol's default port.</param>
    /// <param name="implicitTlsPort">The protocol's implicit-TLS port.</param>
    /// <returns><see langword="true"/> when the stored password may be used with <paramref name="candidate"/>.</returns>
    public static bool IsSameAccount(EmailServerSettings stored, EmailServerSettings candidate, int defaultPort, int implicitTlsPort)
    {
        if (stored is null || candidate is null || !stored.IsConfigured || !candidate.IsConfigured)
        {
            return false;
        }

        return string.Equals(stored.Host.Trim(), candidate.Host.Trim(), StringComparison.OrdinalIgnoreCase) &&
            ResolvePort(stored, defaultPort, implicitTlsPort) == ResolvePort(candidate, defaultPort, implicitTlsPort) &&
            stored.Security == candidate.Security &&
            string.Equals(stored.UserName?.Trim() ?? string.Empty, candidate.UserName?.Trim() ?? string.Empty, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Protects a password for the one account it is typed for: the protocol and the server's host, port, security and
    /// user name are sealed in with it, and <see cref="ConnectAsync"/> only reads it back for that same account.
    /// </summary>
    /// <remarks>
    /// The protected value is stored in the address's settings, which reach places the editor's own checks do not (the
    /// channel endpoints API, a recipe, an import or a copy). Sealing the account in means a protected password copied
    /// next to another server or user name, into the other server's slot (SMTP or IMAP), or with the security turned off,
    /// no longer reads back, so it is never sent anywhere but where it was saved for.
    /// </remarks>
    /// <param name="secretProtector">The protector.</param>
    /// <param name="server">The server settings the password is for.</param>
    /// <param name="defaultPort">The protocol's default port: <see cref="SmtpSubmissionPort"/> or <see cref="ImapPort"/>.</param>
    /// <param name="implicitTlsPort">The protocol's implicit-TLS port.</param>
    /// <param name="password">The password as typed.</param>
    /// <returns>The protected password, or <see langword="null"/> when <paramref name="password"/> is empty.</returns>
    public static string ProtectPassword(IEmailSecretProtector secretProtector, EmailServerSettings server, int defaultPort, int implicitTlsPort, string password)
    {
        ArgumentNullException.ThrowIfNull(secretProtector);
        ArgumentNullException.ThrowIfNull(server);

        var protocol = defaultPort == ImapPort ? ImapProtocol : SmtpProtocol;

        return string.IsNullOrEmpty(password)
            ? null
            : secretProtector.Protect(AccountKey(protocol, server, ResolvePort(server, defaultPort, implicitTlsPort)) + password);
    }

    // The password of the account the settings name, or null when the stored one was protected for another account (or
    // before passwords were sealed to their account) and has to be typed again.
    internal static string UnprotectPassword(IEmailSecretProtector secretProtector, string protocol, EmailServerSettings server, int port)
    {
        var payload = secretProtector.Unprotect(server.Password);

        if (string.IsNullOrEmpty(payload))
        {
            return null;
        }

        var account = AccountKey(protocol, server, port);

        return payload.StartsWith(account, StringComparison.Ordinal)
            ? payload.Substring(account.Length)
            : null;
    }

    // Protocol, host, port, security and user name, compared the way IsSameAccount compares them, ended by a character
    // no typed host or user name holds.
    private static string AccountKey(string protocol, EmailServerSettings server, int port)
        => string.Join(
            '\n',
            protocol,
            server.Host?.Trim().ToLowerInvariant() ?? string.Empty,
            port.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ((int)server.Security).ToString(System.Globalization.CultureInfo.InvariantCulture),
            server.UserName?.Trim().ToLowerInvariant() ?? string.Empty) + '\0';

    /// <summary>
    /// Connects a client and signs it in when the server settings name a user.
    /// </summary>
    /// <param name="client">The MailKit client.</param>
    /// <param name="server">The server settings.</param>
    /// <param name="port">The port to connect to.</param>
    /// <param name="secretProtector">The protector the password is read with.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public static Task ConnectAsync(
        IMailService client,
        EmailServerSettings server,
        int port,
        IEmailSecretProtector secretProtector,
        CancellationToken cancellationToken)
        => ConnectAsync(client, server, port, secretProtector, oauthSignIn: null, cancellationToken);

    /// <summary>
    /// Connects a client and signs it in: with an OAuth access token (XOAUTH2) when one is given, otherwise with the
    /// stored password when the server settings name a user.
    /// </summary>
    /// <param name="client">The MailKit client.</param>
    /// <param name="server">The server settings.</param>
    /// <param name="port">The port to connect to.</param>
    /// <param name="secretProtector">The protector the password is read with.</param>
    /// <param name="oauthSignIn">The mailbox and the access token to sign in with (XOAUTH2), or <see langword="null"/> to
    /// sign in with the password.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task.</returns>
    public static async Task ConnectAsync(
        IMailService client,
        EmailServerSettings server,
        int port,
        IEmailSecretProtector secretProtector,
        EmailOAuthServerSignIn oauthSignIn,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(secretProtector);

        client.Timeout = TimeoutMilliseconds;

        if (oauthSignIn is not null)
        {
            // Checked on every connection, not only when the address is saved: the settings also reach the site through the
            // channel endpoints API, a recipe, an import or a copy.
            if (!OAuth.EmailOAuthProviders.IsMailHost(oauthSignIn.Provider, server.Host))
            {
                throw new EmailOAuthHostNotAllowedException(server.Host.Trim(), oauthSignIn.Provider);
            }

            // The token is asked for before connecting, so a sign-in that stopped working never contacts the server.
            var accessToken = await oauthSignIn.GetAccessTokenAsync(cancellationToken);

            await client.ConnectAsync(server.Host.Trim(), port, ToSocketOptions(server.Security), cancellationToken);

            // A bearer token is a password for the next hour: it is never sent over a connection that is not secure.
            if (!client.IsSecure)
            {
                await client.DisconnectAsync(true, cancellationToken);

                throw new EmailConnectionNotSecureException(server.Host.Trim());
            }

            await client.AuthenticateAsync(new SaslMechanismOAuth2(oauthSignIn.UserName, accessToken), cancellationToken);

            return;
        }

        var signsIn = !string.IsNullOrWhiteSpace(server.UserName);

        // A user name with no password typed is told apart from a password that no longer reads back, so the admin is
        // asked for the right thing. Neither contacts the server.
        if (signsIn && string.IsNullOrEmpty(server.Password))
        {
            throw new EmailPasswordNotStoredException(server.Host.Trim());
        }

        // A password protected for another account (moved next to another server or user name, or with the security
        // turned off) does not read back.
        var protocol = client is MailKit.Net.Imap.IImapClient ? ImapProtocol : SmtpProtocol;
        var password = signsIn ? UnprotectPassword(secretProtector, protocol, server, port) : null;

        if (signsIn && password is null)
        {
            throw new EmailStoredPasswordUnusableException(server.Host.Trim());
        }

        await client.ConnectAsync(server.Host.Trim(), port, ToSocketOptions(server.Security), cancellationToken);

        if (signsIn)
        {
            // "Auto" uses STARTTLS only when the server offers it, so someone in the network path could strip the offer
            // and read the password. The password is only sent in the clear when the admin chose no security.
            if (!client.IsSecure && server.Security != EmailConnectionSecurity.None)
            {
                await client.DisconnectAsync(true, cancellationToken);

                throw new EmailConnectionNotSecureException(server.Host.Trim());
            }

            await client.AuthenticateAsync(server.UserName.Trim(), password, cancellationToken);
        }
    }
}

/// <summary>
/// How a mail server connection signs in with OAuth (XOAUTH2): the mailbox and where its access token comes from.
/// </summary>
/// <param name="UserName">The mailbox to sign in as.</param>
/// <param name="GetAccessTokenAsync">Gets the access token.</param>
public sealed record EmailOAuthServerSignIn(string UserName, Func<CancellationToken, Task<string>> GetAccessTokenAsync)
{
    /// <summary>
    /// Gets the provider the mailbox signed in with, one of <see cref="OAuth.EmailOAuthProviders"/>. The access token is only
    /// sent to that provider's own mail servers, so a sign-in without one connects to none.
    /// </summary>
    public string Provider { get; init; }

    /// <summary>
    /// Makes the OAuth sign-in of one of an address's mail servers, when the address signs in with OAuth for it.
    /// </summary>
    /// <param name="settings">The address's email settings.</param>
    /// <param name="server">The server settings, whose user name names the mailbox when set.</param>
    /// <param name="resource">Which server: <see cref="OAuth.EmailOAuthResource.Imap"/> or <see cref="OAuth.EmailOAuthResource.Smtp"/>.</param>
    /// <param name="tokens">The OAuth token services, empty when the OAuth feature is off.</param>
    /// <returns>The sign-in, or <see langword="null"/> to sign in with the password.</returns>
    public static EmailOAuthServerSignIn For(EmailAddressSettings settings, EmailServerSettings server, OAuth.EmailOAuthResource resource, IEnumerable<OAuth.IEmailOAuthTokenService> tokens)
    {
        var connection = settings?.OAuth;
        var service = tokens?.FirstOrDefault();

        if (connection is not { IsConnected: true } || service is null)
        {
            return null;
        }

        var used = resource == OAuth.EmailOAuthResource.Smtp ? connection.UseForSmtp : connection.UseForImap;

        if (!used)
        {
            return null;
        }

        var userName = !string.IsNullOrWhiteSpace(server?.UserName) ? server.UserName.Trim() : connection.Account;

        return new EmailOAuthServerSignIn(userName, cancellationToken => service.GetAccessTokenAsync(connection, resource, cancellationToken))
        {
            Provider = connection.Provider,
        };
    }
}
