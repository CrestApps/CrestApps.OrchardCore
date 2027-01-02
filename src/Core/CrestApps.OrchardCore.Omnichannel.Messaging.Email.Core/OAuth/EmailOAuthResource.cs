namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.OAuth;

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
