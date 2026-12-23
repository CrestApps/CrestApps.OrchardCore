namespace CrestApps.OrchardCore.FollowUps.Models;

/// <summary>
/// What a kind's handler did with a step.
/// </summary>
public enum FollowUpStepOutcome
{
    /// <summary>
    /// It sent the step.
    /// </summary>
    Sent,

    /// <summary>
    /// It had nothing to send this time; the next step still comes.
    /// </summary>
    Skipped,

    /// <summary>
    /// The follow-up is no longer needed, such as a proposal that was signed: this step and the ones after are canceled.
    /// </summary>
    Stop,

    /// <summary>
    /// It could not send the step now; the step is tried again later with a back-off.
    /// </summary>
    Retry,
}
