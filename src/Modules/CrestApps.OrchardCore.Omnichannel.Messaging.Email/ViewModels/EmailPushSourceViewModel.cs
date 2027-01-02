using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.ViewModels;

/// <summary>
/// The push sources (Microsoft Graph, Gmail) of an email address, on its Email tab.
/// </summary>
public class EmailPushSourceViewModel
{
    /// <summary>
    /// Gets or sets the Gmail Pub/Sub topic.
    /// </summary>
    public string GmailTopicName { get; set; }

    /// <summary>
    /// Gets or sets how the address receives mail, as saved.
    /// </summary>
    [BindNever]
    public Models.EmailInboundMode InboundMode { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the address is signed in with OAuth.
    /// </summary>
    [BindNever]
    public bool OAuthConnected { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the Microsoft Graph source is on.
    /// </summary>
    [BindNever]
    public bool HasGraph { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the Gmail source is on.
    /// </summary>
    [BindNever]
    public bool HasGmail { get; set; }

    /// <summary>
    /// Gets or sets the address Microsoft Graph posts its notifications to.
    /// </summary>
    [BindNever]
    public string GraphNotificationUrl { get; set; }

    /// <summary>
    /// Gets or sets the address the Gmail push subscription posts to, with the site's key.
    /// </summary>
    [BindNever]
    public string GmailPushUrl { get; set; }

    /// <summary>
    /// Gets or sets when the mailbox was last read.
    /// </summary>
    [BindNever]
    public DateTime? LastSucceededUtc { get; set; }

    /// <summary>
    /// Gets or sets why the last read failed.
    /// </summary>
    [BindNever]
    public string LastError { get; set; }

    /// <summary>
    /// Gets or sets when the push subscription ends; it is renewed before.
    /// </summary>
    [BindNever]
    public DateTime? SubscriptionExpiresUtc { get; set; }
}
