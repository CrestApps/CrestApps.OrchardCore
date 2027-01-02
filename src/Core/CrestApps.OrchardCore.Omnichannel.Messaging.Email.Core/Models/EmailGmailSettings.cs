namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;

/// <summary>
/// How Gmail tells the site about new mail: the Google Cloud Pub/Sub topic the mailbox's watch publishes to.
/// </summary>
public sealed class EmailGmailSettings
{
    /// <summary>
    /// Gets or sets the full name of the Pub/Sub topic, such as <c>projects/contoso-mail/topics/support-inbox</c>. Gmail
    /// must be allowed to publish to it, and its push subscription must post to the site's Gmail push address.
    /// </summary>
    public string TopicName { get; set; }
}
