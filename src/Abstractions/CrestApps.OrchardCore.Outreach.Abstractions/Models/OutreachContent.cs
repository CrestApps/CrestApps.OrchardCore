namespace CrestApps.OrchardCore.Outreach.Models;

/// <summary>
/// A message rendered for one recipient.
/// </summary>
public sealed class OutreachContent
{
    /// <summary>
    /// Gets or sets the subject, for channels that have one.
    /// </summary>
    public string Subject { get; set; }

    /// <summary>
    /// Gets or sets the body.
    /// </summary>
    public string Body { get; set; }

    /// <summary>
    /// Gets or sets whether the body is HTML.
    /// </summary>
    public bool IsHtml { get; set; }

    /// <summary>
    /// Gets or sets the plain-text version of an HTML body, for a sender that sends both, or keeps the text where people
    /// read the message (a conversation in the messaging workspace). Ignored when the body is not HTML.
    /// </summary>
    public string TextBody { get; set; }

    /// <summary>
    /// Gets or sets the unsubscribe link the message carries, when it carries its own. A sender that adds one-click
    /// unsubscribe headers points them at this link rather than at a link of its own.
    /// </summary>
    public string UnsubscribeUrl { get; set; }
}
