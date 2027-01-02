using System.Security.Claims;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Attachments;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Models;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;

/// <summary>
/// A request to send an outbound message on a conversation.
/// </summary>
public sealed class MessagingSendRequest
{
    /// <summary>
    /// Gets or sets the identifier of the conversation to reply on.
    /// </summary>
    public string ConversationId { get; set; }

    /// <summary>
    /// Gets or sets the message body.
    /// </summary>
    public string Body { get; set; }

    /// <summary>
    /// Gets or sets the subject line, on a channel that supports one.
    /// </summary>
    public string Subject { get; set; }

    /// <summary>
    /// Gets or sets the media URLs to attach, on a channel that supports media.
    /// </summary>
    public IList<string> MediaUrls { get; set; } = [];

    /// <summary>
    /// Gets or sets the pictures to send, already kept in the attachment store, on a channel that supports media.
    /// The provider is given a signed link to each.
    /// </summary>
    public IList<MessagingAttachment> Attachments { get; set; } = [];

    /// <summary>
    /// Gets or sets the identifier of the agent sending the message. Null for a system-sent message such as an
    /// auto-reply.
    /// </summary>
    public string ActingAgentId { get; set; }

    /// <summary>
    /// Gets or sets the principal the send is authorized as. When set, the conversation-level rule is enforced
    /// again inside the service, so a caller that skipped the controller check still cannot send on a thread it
    /// does not own. Null for a system-sent message such as an auto-reply.
    /// </summary>
    public ClaimsPrincipal Principal { get; set; }
}

/// <summary>
/// A request to send a message to a contact address, in the contact's existing conversation on the channel or in a
/// new one. Bulk mail (a <see cref="MessagingOutboundPurpose.Broadcast"/> or an
/// <see cref="MessagingOutboundPurpose.Outreach"/> message) opens no conversation: it joins one the contact already has,
/// and is otherwise kept against the contact's address until they reply.
/// </summary>
public sealed class MessagingDirectSendRequest
{
    /// <summary>
    /// Gets or sets the technical name of the channel to send on.
    /// </summary>
    public string Channel { get; set; }

    /// <summary>
    /// Gets or sets our address the message leaves from.
    /// </summary>
    public string ServiceAddress { get; set; }

    /// <summary>
    /// Gets or sets the contact's address.
    /// </summary>
    public string ContactAddress { get; set; }

    /// <summary>
    /// Gets or sets the subject line, on a channel that supports one.
    /// </summary>
    public string Subject { get; set; }

    /// <summary>
    /// Gets or sets the message body. When <see cref="HtmlBody"/> is set, it is the plain-text version of it, which the
    /// workspace shows.
    /// </summary>
    public string Body { get; set; }

    /// <summary>
    /// Gets or sets the ready-made HTML body, on a channel that sends HTML (an email). It is sent as written and kept on
    /// the message, so a message held back or retried later goes out the same.
    /// </summary>
    public string HtmlBody { get; set; }

    /// <summary>
    /// Gets or sets the unsubscribe link the message carries itself, when it carries its own (see
    /// <see cref="MessagingOutboundMessage.UnsubscribeUrl"/>).
    /// </summary>
    public string UnsubscribeUrl { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the agent sending the message. Null for a message automation sends.
    /// </summary>
    public string ActingAgentId { get; set; }

    /// <summary>
    /// Gets or sets why the message is being sent.
    /// </summary>
    public MessagingOutboundPurpose Purpose { get; set; }

    /// <summary>
    /// Gets or sets what the message is for, one of the consent purposes, when the sender knows it (see
    /// <see cref="MessagingOutboundMessage.ContactPurpose"/>).
    /// </summary>
    public string ContactPurpose { get; set; }

    /// <summary>
    /// Gets or sets who said what the message is for.
    /// </summary>
    public string ContactPurposeSetBy { get; set; }

    /// <summary>
    /// Gets or sets the identifier a bulk message's outcome is counted under: the broadcast it is sent for, or, for a
    /// message another outreach run sends (a marketing campaign's), that run. The message carries it, so a message the
    /// channel holds back is counted there when it is sent, or fails, later.
    /// </summary>
    public string BroadcastId { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the campaign the message is sent for, such as the campaign of the dialer call a
    /// workflow follows up. The contact's conversation is moved to it, so the routing rules that name the campaign take
    /// the contact's reply and the inbox lists the conversation under it.
    /// </summary>
    public string CampaignId { get; set; }
}

/// <summary>
/// The outcome of a send.
/// </summary>
public sealed class MessagingSendResult
{
    /// <summary>
    /// Gets or sets a value indicating whether the provider accepted the message.
    /// </summary>
    public bool Succeeded { get; set; }

    /// <summary>
    /// Gets or sets the persisted outbound message, when one was created.
    /// </summary>
    public OmnichannelMessage Message { get; set; }

    /// <summary>
    /// Gets or sets the error text when the send failed or was refused.
    /// </summary>
    public string Error { get; set; }

    /// <summary>
    /// Creates a failed result carrying the given error.
    /// </summary>
    public static MessagingSendResult Failed(string error) => new() { Succeeded = false, Error = error };
}

/// <summary>
/// A normalized delivery receipt from a provider webhook.
/// </summary>
public sealed class MessageDeliveryReceipt
{
    /// <summary>
    /// Gets or sets the technical name of the channel the message was sent on.
    /// </summary>
    public string Channel { get; set; }

    /// <summary>
    /// Gets or sets our address the message was sent from.
    /// </summary>
    public string ServiceAddress { get; set; }

    /// <summary>
    /// Gets or sets the contact address the message was sent to.
    /// </summary>
    public string ContactAddress { get; set; }

    /// <summary>
    /// Gets or sets the provider's message identifier, when known.
    /// </summary>
    public string ProviderMessageId { get; set; }

    /// <summary>
    /// Gets or sets the normalized delivery status.
    /// </summary>
    public MessageDeliveryStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the provider error code, when the message failed.
    /// </summary>
    public string ErrorCode { get; set; }
}
