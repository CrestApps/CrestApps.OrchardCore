namespace CrestApps.OrchardCore.Omnichannel.Messaging.Core;

/// <summary>
/// The lock of the jobs that change messaging conversations: receive e-mail, assign, reassign and watch the response time.
/// They are due every minute and a conversation is saved without a concurrency check, so without it one would undo what
/// another saved, such as an assignment the agent was already told about.
/// </summary>
public static class MessagingJobLocks
{
    /// <summary>
    /// The name of the lock.
    /// </summary>
    public const string Conversations = "Messaging.Conversations";

    /// <summary>
    /// The longest a job that shares the lock can hold it.
    /// </summary>
    public static readonly TimeSpan Expiration = TimeSpan.FromMinutes(10);

    /// <summary>
    /// How long a job waits for the others: longer than two of them can hold the lock, so none skips its turn. Waiting
    /// doesn't pile up, since a job isn't queued again while its run waits.
    /// </summary>
    public static readonly TimeSpan Timeout = 2 * Expiration + TimeSpan.FromSeconds(30);
}
