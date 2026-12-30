namespace CrestApps.OrchardCore.AI.Core;

/// <summary>
/// The lock of the jobs that change AI conversations: close them, redact them, follow up on them, answer them. The jobs of
/// a tenant run at the same time and a conversation is saved without a concurrency check, so without it one would undo what
/// another saved, such as reopen a conversation that was just closed.
/// </summary>
public static class AIConversationJobLocks
{
    /// <summary>
    /// The name of the lock.
    /// </summary>
    public const string Conversations = "AI.Conversations";

    /// <summary>
    /// How long every job that shares the lock can hold it. The long ones stop before that, and go on in their next run.
    /// </summary>
    public static readonly TimeSpan Expiration = TimeSpan.FromMinutes(5);
}
