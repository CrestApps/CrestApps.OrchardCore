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
    /// The longest a job that shares the lock can hold it.
    /// </summary>
    public static readonly TimeSpan Expiration = TimeSpan.FromMinutes(5);

    /// <summary>
    /// How long a job waits for the others: longer than two of them can hold the lock, so none skips its turn. Waiting
    /// doesn't pile up, since a job isn't queued again while its run waits.
    /// </summary>
    public static readonly TimeSpan Timeout = 2 * Expiration + TimeSpan.FromSeconds(30);
}
