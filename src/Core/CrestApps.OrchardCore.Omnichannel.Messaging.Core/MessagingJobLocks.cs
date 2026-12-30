namespace CrestApps.OrchardCore.Omnichannel.Messaging.Core;

/// <summary>
/// The lock of the jobs that change messaging conversations: assign, reassign and watch the response time.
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
    /// How long every job that shares the lock can hold it. The long ones stop before that, and go on in their next run.
    /// </summary>
    public static readonly TimeSpan Expiration = TimeSpan.FromMinutes(5);
}
