namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;

/// <summary>
/// How mail sent to an email address reaches the workspace.
/// </summary>
public enum EmailInboundMode
{
    /// <summary>
    /// The address only sends. Mail sent to it is not received.
    /// </summary>
    None,

    /// <summary>
    /// The email provider posts each email to the site's inbound email webhook, as SendGrid, Mailgun, Postmark and
    /// Amazon SES can.
    /// </summary>
    Webhook,

    /// <summary>
    /// The site reads the address's mailbox over IMAP, which works with any mail host, including those that cannot
    /// call a webhook.
    /// </summary>
    Mailbox,

    /// <summary>
    /// Microsoft Graph tells the site about new mail with change notifications, and the site reads it with a delta query,
    /// signed in to the Microsoft 365 mailbox with OAuth.
    /// </summary>
    MicrosoftGraph,

    /// <summary>
    /// Gmail tells the site about new mail through Google Cloud Pub/Sub, and the site reads it from the mailbox's history,
    /// signed in to the Google mailbox with OAuth.
    /// </summary>
    Gmail,
}
