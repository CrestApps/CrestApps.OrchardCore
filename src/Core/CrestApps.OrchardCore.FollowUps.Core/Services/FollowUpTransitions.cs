using CrestApps.OrchardCore.FollowUps.Models;

namespace CrestApps.OrchardCore.FollowUps.Core.Services;

/// <summary>
/// The changes a follow-up goes through, shared by the service that people and modules change it with and the queue that
/// sends its steps.
/// </summary>
internal static class FollowUpTransitions
{
    /// <summary>
    /// Cancels an open follow-up and its steps still to come.
    /// </summary>
    public static void Cancel(FollowUp followUp, string reason, DateTime now)
    {
        foreach (var step in followUp.Steps.Where(step => step.Status == FollowUpStepStatus.Scheduled))
        {
            CloseStep(step, FollowUpStepStatus.Canceled, reason, now);
        }

        Close(followUp, FollowUpState.Canceled, reason, now);
    }

    /// <summary>
    /// Completes an open follow-up whose last step is behind it.
    /// </summary>
    public static void Complete(FollowUp followUp, DateTime now)
        => Close(followUp, FollowUpState.Completed, reason: null, now);

    /// <summary>
    /// Records what became of a step on the follow-up as it is stored now. A follow-up that was canceled in the meantime
    /// stays canceled, and one that was paused stays paused while it has steps left.
    /// </summary>
    /// <returns><see langword="false"/> when the step is recorded as sent already, or is gone.</returns>
    public static bool RecordStep(FollowUp followUp, int stepNumber, FollowUpStepResult result, DateTime now)
    {
        var step = followUp.Steps.FirstOrDefault(step => step.Number == stepNumber);

        if (step is null || step.Status == FollowUpStepStatus.Sent)
        {
            return false;
        }

        var status = result.Outcome switch
        {
            FollowUpStepOutcome.Skipped => FollowUpStepStatus.Skipped,
            FollowUpStepOutcome.Stop => FollowUpStepStatus.Canceled,
            _ => FollowUpStepStatus.Sent,
        };

        CloseStep(step, status, result.Note, now);

        if (followUp.IsOpen && result.Outcome == FollowUpStepOutcome.Stop)
        {
            Cancel(followUp, result.Note, now);
        }

        CompleteWhenDone(followUp, now);

        return true;
    }

    /// <summary>
    /// Gives up on the step that is due after its last try failed; the steps after it still come.
    /// </summary>
    /// <returns>The step, or <see langword="null"/> when none is scheduled.</returns>
    public static FollowUpStep GiveUpStep(FollowUp followUp, string error, DateTime now)
    {
        if (followUp.GetNextStep() is not { } step)
        {
            return null;
        }

        CloseStep(step, FollowUpStepStatus.Failed, error, now);
        CompleteWhenDone(followUp, now);

        return step;
    }

    private static void CompleteWhenDone(FollowUp followUp, DateTime now)
    {
        if (followUp.IsOpen && followUp.GetNextStep() is null)
        {
            Complete(followUp, now);
        }
    }

    private static void CloseStep(FollowUpStep step, FollowUpStepStatus status, string note, DateTime now)
    {
        step.Status = status;
        step.CompletedUtc = now;
        step.Note = note;
    }

    private static void Close(FollowUp followUp, FollowUpState state, string reason, DateTime now)
    {
        followUp.State = state;
        followUp.StateReason = reason;
        followUp.PausedUtc = null;
        followUp.ClosedUtc = now;
    }
}
