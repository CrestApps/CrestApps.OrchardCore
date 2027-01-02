using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Transports;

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
