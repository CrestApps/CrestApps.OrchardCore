namespace CrestApps.OrchardCore.AI.Core.Conversations;

/// <summary>
/// Kept on a chat session: how far its messages were reported to the <see cref="IAIConversationTurnHandler"/>s. One
/// complete answer can follow several messages, because a message can join an answer while the AI works on it and an
/// answer can be stopped, so the next report starts after this one.
/// </summary>
/// <remarks>
/// A session gets it when it starts, with no message. A session without it is older than this, and only its last
/// message and answer are reported the first time.
/// </remarks>
public sealed class ReportedConversationTurns
{
    /// <summary>
    /// Gets or sets the id of the last message of the session when its turns were last reported, or
    /// <see langword="null"/> when none was reported yet.
    /// </summary>
    public string LastPromptId { get; set; }
}
