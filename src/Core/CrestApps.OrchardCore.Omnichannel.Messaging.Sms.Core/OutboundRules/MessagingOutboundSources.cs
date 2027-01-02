namespace CrestApps.OrchardCore.Omnichannel.Messaging.Sms.OutboundRules;

/// <summary>
/// Names the ways the messaging workspace texts people.
/// </summary>
public static class MessagingOutboundSources
{
    /// <summary>
    /// A text a person writes in a conversation.
    /// </summary>
    public const string Reply = "messaging.reply";

    /// <summary>
    /// The workspace's own acknowledgement of a text that came in.
    /// </summary>
    public const string AutoReply = "messaging.auto-reply";

    /// <summary>
    /// One of many texts to a list of people.
    /// </summary>
    public const string Broadcast = "messaging.broadcast";

    /// <summary>
    /// A text of a workflow or other automation.
    /// </summary>
    public const string Automation = "messaging.automation";
}
