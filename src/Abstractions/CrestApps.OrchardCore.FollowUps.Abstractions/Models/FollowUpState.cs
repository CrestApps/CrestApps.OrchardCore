namespace CrestApps.OrchardCore.FollowUps.Models;

/// <summary>
/// Where a follow-up is in its life.
/// </summary>
public enum FollowUpState
{
    /// <summary>
    /// Its steps are sent when they are due.
    /// </summary>
    Active,

    /// <summary>
    /// Held: no step is sent until it is resumed. Resuming moves the steps still to come later by the time it was
    /// paused, so they keep their spacing.
    /// </summary>
    Paused,

    /// <summary>
    /// Every step was sent or skipped.
    /// </summary>
    Completed,

    /// <summary>
    /// Stopped before its last step, by a person, by the module that scheduled it or by its kind's handler.
    /// </summary>
    Canceled,
}
