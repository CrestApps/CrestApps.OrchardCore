using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Attachments;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;

/// <summary>
/// One outbound message handed to a channel to deliver.
/// </summary>
public sealed class MessagingOutboundMessage
{
    /// <summary>
    /// Gets or sets our address the message leaves from, which selects the endpoint and so the provider.
    /// </summary>
    public string ServiceAddress { get; set; }

    /// <summary>
    /// Gets or sets the contact's address the message is delivered to.
    /// </summary>
    public string ContactAddress { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the workspace conversation the message belongs to, when it belongs to one. A
    /// channel that threads its messages (an email channel's <c>In-Reply-To</c> and <c>Re:</c> subject) reads the
    /// conversation's earlier messages through it.
    /// </summary>
    public string ConversationId { get; set; }

    /// <summary>
    /// Gets or sets the inbound message this message answers, when the sender knows it: an auto-reply or an AI agent
    /// answers the message that just arrived, which may not be stored in the conversation yet. When it is not set, a
    /// threading channel answers the conversation's latest inbound message.
    /// </summary>
    public OmnichannelMessage ReplyTo { get; set; }

    /// <summary>
    /// Gets or sets why the message is being sent.
    /// </summary>
    public MessagingOutboundPurpose Purpose { get; set; }

    /// <summary>
    /// Gets or sets what the message is for, one of the consent purposes, when the sender knows it. A channel the
    /// outbound rules guard takes the campaign's otherwise, and marketing when nobody said.
    /// </summary>
    public string ContactPurpose { get; set; }

    /// <summary>
    /// Gets or sets who said what the message is for.
    /// </summary>
    public string ContactPurposeSetBy { get; set; }

    /// <summary>
    /// Gets or sets the campaign the message is sent for.
    /// </summary>
    public string CampaignId { get; set; }

    /// <summary>
    /// Gets or sets the contact's content item, when the sender knows it.
    /// </summary>
    public string ContactContentItemId { get; set; }

    /// <summary>
    /// Gets or sets the key of this attempt, which stays the same when the same attempt is made again after a restart.
    /// </summary>
    public string AttemptKey { get; set; }

    /// <summary>
    /// Gets or sets the subject line, on a channel that supports one. A channel may derive one when it is empty, as
    /// an email channel does from the conversation it replies on.
    /// </summary>
    public string Subject { get; set; }

    /// <summary>
    /// Gets or sets the message body. When <see cref="HtmlBody"/> is set, it is the plain-text version of it that the
    /// conversation shows; an email channel makes its text part from the HTML itself.
    /// </summary>
    public string Body { get; set; }

    /// <summary>
    /// Gets or sets the ready-made HTML body, on a channel that sends HTML (an email), such as a marketing campaign's
    /// newsletter. The channel sends it as written, with no signature added: it carries its own unsubscribe link. When it
    /// is not set, the channel builds the HTML from <see cref="Body"/>.
    /// </summary>
    public string HtmlBody { get; set; }

    /// <summary>
    /// Gets or sets the unsubscribe link the message carries itself, such as a link to the site's e-mail preferences page
    /// that stops one mailing list. A channel that sends one-click unsubscribe headers points them at it, rather than at
    /// its own link that stops all of the address's mail.
    /// </summary>
    public string UnsubscribeUrl { get; set; }

    /// <summary>
    /// Gets or sets the public links to the media to attach, on a channel whose provider downloads the files itself
    /// (see <see cref="MessagingAttachmentCapabilities.DeliveredAsLinks"/>).
    /// </summary>
    public IList<string> MediaUrls { get; set; } = [];

    /// <summary>
    /// Gets or sets the files to attach, kept in the attachment store, so a channel that embeds files in the message
    /// itself (an email) reads them from the store rather than downloading its own links.
    /// </summary>
    public IList<MessagingAttachment> Attachments { get; set; } = [];
}
