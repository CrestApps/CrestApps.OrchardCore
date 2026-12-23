namespace CrestApps.OrchardCore.FollowUps.Core.Services;

/// <summary>
/// What a run of a claimed follow-up came to, and so how its claim is settled.
/// </summary>
internal readonly record struct FollowUpStepRun(FollowUpStepRunKind Kind, DateTime? NextUtc = null, string Message = null, bool CountsAttempt = true)
{
    public static FollowUpStepRun Done()
        => new(FollowUpStepRunKind.Done);

    public static FollowUpStepRun Wait(DateTime nextUtc)
        => new(FollowUpStepRunKind.Wait, nextUtc);

    public static FollowUpStepRun Retry(string message, bool countsAttempt = true)
        => new(FollowUpStepRunKind.Retry, Message: message, CountsAttempt: countsAttempt);

    public static FollowUpStepRun Lost()
        => new(FollowUpStepRunKind.Lost);
}

/// <summary>
/// The ways a claimed follow-up is settled.
/// </summary>
internal enum FollowUpStepRunKind
{
    /// <summary>
    /// Nothing is left to send, or it is paused or closed: the item is completed and no longer claimed.
    /// </summary>
    Done,

    /// <summary>
    /// A step is waiting: the item goes back to pending, due at <see cref="FollowUpStepRun.NextUtc"/>.
    /// </summary>
    Wait,

    /// <summary>
    /// The step failed: the item is retried with a back-off.
    /// </summary>
    Retry,

    /// <summary>
    /// The claim was lost to a person or another worker, so there is nothing to settle.
    /// </summary>
    Lost,
}
