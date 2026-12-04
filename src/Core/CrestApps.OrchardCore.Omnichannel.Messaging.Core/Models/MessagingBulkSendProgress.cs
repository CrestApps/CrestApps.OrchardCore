namespace CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;

/// <summary>
/// How far a bulk send (a broadcast, a marketing campaign) has got when the channel held some of its messages back:
/// what its outreach run counted, put together with what the outbox later did with the held messages, so a held message
/// is never shown as sent.
/// </summary>
/// <param name="Sent">How many recipients the message was actually sent to.</param>
/// <param name="Queued">How many held-back messages still wait in the outbox.</param>
/// <param name="Failed">How many recipients the message could not be sent to, at once or after being queued.</param>
/// <param name="SkippedLater">How many held-back messages the outbox dropped without sending: the send was canceled,
/// or the person opted out or left the list while they waited.</param>
public readonly record struct MessagingBulkSendProgress(int Sent, int Queued, int Failed, int SkippedLater)
{
    /// <summary>
    /// Puts a run's counts together with what the outbox did with the messages the channel held back.
    /// </summary>
    /// <param name="accepted">How many messages the run counted as sent, the held ones included.</param>
    /// <param name="held">How many of those the channel held back for the outbox to send.</param>
    /// <param name="failed">How many sends the run counted as failed.</param>
    /// <param name="outcome">What the outbox did with the held messages, or <see langword="null"/> when nothing yet.</param>
    /// <returns>The progress to show.</returns>
    public static MessagingBulkSendProgress From(int accepted, int held, int failed, MessagingBroadcastQueueOutcome outcome)
    {
        var sentLater = outcome?.Sent ?? 0;
        var failedLater = outcome?.Failed ?? 0;
        var skippedLater = outcome?.Skipped ?? 0;
        var queued = Math.Max(0, held - sentLater - failedLater - skippedLater);

        return new(Math.Max(0, accepted - queued - failedLater - skippedLater), queued, failed + failedLater, skippedLater);
    }
}
