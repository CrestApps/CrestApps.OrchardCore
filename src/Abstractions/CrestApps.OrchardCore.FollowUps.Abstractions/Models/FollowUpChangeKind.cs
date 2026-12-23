namespace CrestApps.OrchardCore.FollowUps.Models;

/// <summary>
/// What happened to a follow-up.
/// </summary>
public enum FollowUpChangeKind
{
    /// <summary>
    /// It was scheduled.
    /// </summary>
    Scheduled,

    /// <summary>
    /// One of its steps came due and was sent by the kind's handler, or is sent by the observers now when the kind has no
    /// handler. A workflow started by the Follow-up Due event starts from it, once per step.
    /// </summary>
    StepDue,

    /// <summary>
    /// One of its steps was skipped.
    /// </summary>
    StepSkipped,

    /// <summary>
    /// One of its steps was given up on after every try to send it failed.
    /// </summary>
    StepFailed,

    /// <summary>
    /// It was paused.
    /// </summary>
    Paused,

    /// <summary>
    /// It was resumed.
    /// </summary>
    Resumed,

    /// <summary>
    /// It was canceled before its last step.
    /// </summary>
    Canceled,

    /// <summary>
    /// Its last step was sent or skipped.
    /// </summary>
    Completed,
}
