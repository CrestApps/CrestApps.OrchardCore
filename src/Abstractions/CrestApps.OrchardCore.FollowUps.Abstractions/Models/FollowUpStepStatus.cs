namespace CrestApps.OrchardCore.FollowUps.Models;

/// <summary>
/// What became of a step of a follow-up.
/// </summary>
public enum FollowUpStepStatus
{
    /// <summary>
    /// Waiting for its due time.
    /// </summary>
    Scheduled,

    /// <summary>
    /// Sent, once.
    /// </summary>
    Sent,

    /// <summary>
    /// Passed over without sending: the kind was turned off, or its handler had nothing to send.
    /// </summary>
    Skipped,

    /// <summary>
    /// Never sent, because the follow-up was canceled first.
    /// </summary>
    Canceled,

    /// <summary>
    /// Not sent: every try failed. The steps after it still come.
    /// </summary>
    Failed,
}
