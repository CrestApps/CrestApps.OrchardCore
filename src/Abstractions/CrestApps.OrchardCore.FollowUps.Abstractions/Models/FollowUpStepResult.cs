namespace CrestApps.OrchardCore.FollowUps.Models;

/// <summary>
/// What a kind's handler did with a step, and why.
/// </summary>
public sealed class FollowUpStepResult
{
    private FollowUpStepResult(FollowUpStepOutcome outcome, string note)
    {
        Outcome = outcome;
        Note = note;
    }

    /// <summary>
    /// Gets what the handler did.
    /// </summary>
    public FollowUpStepOutcome Outcome { get; }

    /// <summary>
    /// Gets what the handler said: what it sent, why it skipped or stopped, or the error to retry on.
    /// </summary>
    public string Note { get; }

    /// <summary>
    /// The step was sent.
    /// </summary>
    /// <param name="note">What was sent, for the log; optional.</param>
    /// <returns>The result.</returns>
    public static FollowUpStepResult Sent(string note = null)
        => new(FollowUpStepOutcome.Sent, note);

    /// <summary>
    /// The step had nothing to send.
    /// </summary>
    /// <param name="reason">Why.</param>
    /// <returns>The result.</returns>
    public static FollowUpStepResult Skipped(string reason)
        => new(FollowUpStepOutcome.Skipped, reason);

    /// <summary>
    /// The follow-up is no longer needed: this step and the ones after are canceled.
    /// </summary>
    /// <param name="reason">Why.</param>
    /// <returns>The result.</returns>
    public static FollowUpStepResult Stop(string reason)
        => new(FollowUpStepOutcome.Stop, reason);

    /// <summary>
    /// The step could not be sent now and is tried again later.
    /// </summary>
    /// <param name="error">Why.</param>
    /// <returns>The result.</returns>
    public static FollowUpStepResult Retry(string error)
        => new(FollowUpStepOutcome.Retry, error);
}
