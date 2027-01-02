using CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth;
using MailKit.Security;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Transports;

/// <summary>
/// Describes why connecting or signing in to a mail server failed, in words that are safe to show to whoever typed the
/// settings. Test Connection, the mailbox status and the SMTP transport all use it, so they say the same thing and one
/// translation covers them.
/// </summary>
public sealed class EmailConnectionFailures
{
    private readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="EmailConnectionFailures"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public EmailConnectionFailures(IStringLocalizer<EmailConnectionFailures> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <summary>
    /// Describes a failure to connect or sign in.
    /// </summary>
    /// <remarks>
    /// Only a refused sign-in, a server that offered no encryption, a missing password, a stored password saved for
    /// other settings, a server that isn't the OAuth provider's and an OAuth sign-in that gave no token are told apart. Every other failure gets the same words, because the exception's own message
    /// (connection refused, no such host, an unexpected greeting) would tell whether a host and port answer, which would
    /// turn the connection test into a probe of the site's own network. The exception belongs in the log.
    /// </remarks>
    /// <param name="exception">The failure.</param>
    /// <returns>The words to show, in the current culture.</returns>
    public string Describe(Exception exception)
        => exception switch
        {
            AuthenticationException => S["The mail server refused the sign-in. Check the user name and password (or app password)."],
            EmailConnectionNotSecureException notSecure => S["The mail server at '{0}' did not offer an encrypted connection, so the password was not sent. Choose STARTTLS or SSL/TLS, or 'None' to send it unencrypted.", notSecure.Host],
            EmailPasswordNotStoredException notStored => S["No password is stored for the mail server at '{0}', so it was not contacted. Type the password on the address.", notStored.Host],
            EmailStoredPasswordUnusableException unusable => S["The stored password for the mail server at '{0}' was saved for other settings, so it was not sent. Type the password again on the address.", unusable.Host],
            EmailOAuthHostNotAllowedException notAllowed => S["'{0}' is not one of the mail servers of the provider the address signs in with, so it was not contacted. Enter the provider's own server on the address.", notAllowed.Host],
            EmailOAuthSignInException { IsDisabled: true } => S["The address's sign-in with its email provider no longer works. Sign in again on the address."],
            EmailOAuthSignInException => S["The address's email provider did not give access just now. If this keeps happening, sign in again on the address; the details are in the site's log."],
            _ => S["The mail server could not be reached, or it did not answer as a mail server. Check the host, port and security; the details are in the site's log."],
        };
}
