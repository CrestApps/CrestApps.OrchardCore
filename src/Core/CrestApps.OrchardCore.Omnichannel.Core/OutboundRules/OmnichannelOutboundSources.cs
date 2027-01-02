namespace CrestApps.OrchardCore.Omnichannel.Core.OutboundRules;

/// <summary>
/// Names the ways Omnichannel reaches somebody by phone or by text.
/// </summary>
public static class OmnichannelOutboundSources
{
    /// <summary>
    /// A call an AI places and holds.
    /// </summary>
    public const string AIVoice = "omnichannel.ai-voice";

    /// <summary>
    /// A call an AI holds and connects to somebody else.
    /// </summary>
    public const string AIVoiceTransfer = "omnichannel.ai-voice-transfer";

    /// <summary>
    /// The first text of a conversation an AI starts.
    /// </summary>
    public const string AIText = "omnichannel.ai-text";

    /// <summary>
    /// A text an AI sends to somebody who wrote to it.
    /// </summary>
    public const string AITextReply = "omnichannel.ai-text-reply";

    /// <summary>
    /// A later text of an AI to somebody who hasn't answered.
    /// </summary>
    public const string AITextReminder = "omnichannel.ai-text-reminder";

    /// <summary>
    /// The one answer to somebody who asked to stop, to start again, or for help.
    /// </summary>
    public const string KeywordReply = "omnichannel.keyword-reply";
}
