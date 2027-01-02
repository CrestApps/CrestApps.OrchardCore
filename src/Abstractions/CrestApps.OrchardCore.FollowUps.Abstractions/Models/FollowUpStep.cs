namespace CrestApps.OrchardCore.FollowUps.Models;

/// <summary>
/// One step of a follow-up, such as the reminder two days after a proposal was sent, and its entry in the send-once log:
/// a step is marked <see cref="FollowUpStepStatus.Sent"/> right after its handler sent it, even when the follow-up was
/// paused or canceled meanwhile, and a step marked sent is never sent again.
/// </summary>
public sealed class FollowUpStep
{
    /// <summary>
    /// Gets or sets the step's number, starting at 1.
    /// </summary>
    public int Number { get; set; }

    /// <summary>
    /// Gets or sets how long after the follow-up's anchor the step is due; negative for a step before it. Whole days are counted on the calendar of the
    /// site's time zone, so a step keeps its time of day across a daylight saving change.
    /// </summary>
    public TimeSpan Offset { get; set; }

    /// <summary>
    /// Gets or sets when the step is due, in UTC. It is sent at the first time in its kind's send window from then.
    /// </summary>
    public DateTime DueUtc { get; set; }

    /// <summary>
    /// Gets or sets what became of the step.
    /// </summary>
    public FollowUpStepStatus Status { get; set; }

    /// <summary>
    /// Gets or sets when the step was sent, skipped or canceled, in UTC.
    /// </summary>
    public DateTime? CompletedUtc { get; set; }

    /// <summary>
    /// Gets or sets why the step was skipped or canceled, or what the handler said it sent.
    /// </summary>
    public string Note { get; set; }
}
