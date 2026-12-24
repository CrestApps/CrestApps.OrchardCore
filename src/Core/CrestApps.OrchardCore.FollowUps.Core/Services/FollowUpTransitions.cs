using CrestApps.OrchardCore.FollowUps.Core.Models;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.WorkQueues;

namespace CrestApps.OrchardCore.FollowUps.Core.Services;

/// <summary>
/// The changes a stored follow-up goes through, whether a person, a module or the queue makes them. The tries and the
/// last error belong to the step that is due, so they start over exactly when that step is behind it.
/// </summary>
internal static class FollowUpTransitions
{
    // More changes than nodes can be applying at the same time.
    private const int MaxAppliedChanges = 20;

    /// <summary>
    /// Applies a change someone asked for, and remembers that it was applied.
    /// </summary>
    /// <returns><see langword="false"/> when the follow-up is not in a state the change means anything in.</returns>
    public static bool Apply(FollowUp followUp, FollowUpRequestedChange change)
    {
        followUp.AppliedChangeIds.Add(change.ItemId);

        while (followUp.AppliedChangeIds.Count > MaxAppliedChanges)
        {
            followUp.AppliedChangeIds.RemoveAt(0);
        }

        if (change.ErasesPersonalData)
        {
            Erase(followUp, change.RequestedUtc);
        }

        var changed = change.Kind switch
        {
            FollowUpChangeKind.Paused => Pause(followUp, change.Reason, change.RequestedUtc),
            FollowUpChangeKind.Resumed => Resume(followUp, change.RequestedUtc),
            FollowUpChangeKind.Canceled => Cancel(followUp, change.Reason, change.RequestedUtc),
            _ => false,
        };

        if (changed)
        {
            followUp.StateChangedBy = change.Actor;
        }

        return changed;
    }

    /// <summary>
    /// Removes what a follow-up keeps about the person it is for. What was sent and when stays.
    /// </summary>
    public static void Erase(FollowUp followUp, DateTime now)
    {
        followUp.Recipient = default;
        followUp.Data = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        followUp.StateReason = null;
        followUp.LastError = null;
        followUp.ErasedUtc = now;

        foreach (var step in followUp.Steps)
        {
            step.Note = null;
        }
    }

    /// <summary>
    /// Holds an active follow-up.
    /// </summary>
    public static bool Pause(FollowUp followUp, string reason, DateTime now)
    {
        if (followUp.State != FollowUpState.Active)
        {
            return false;
        }

        followUp.State = FollowUpState.Paused;
        followUp.StateReason = reason;
        followUp.PausedUtc = now;
        TakeOffQueue(followUp);

        return true;
    }

    /// <summary>
    /// Lets a paused follow-up go on, with its steps later by the time it was paused.
    /// </summary>
    public static bool Resume(FollowUp followUp, DateTime now)
    {
        if (followUp.State != FollowUpState.Paused)
        {
            return false;
        }

        // The steps still to come move later by the time the follow-up was paused, so they keep their spacing.
        if (followUp.PausedUtc is { } pausedUtc && now > pausedUtc)
        {
            var paused = now - pausedUtc;

            foreach (var step in followUp.Steps.Where(step => step.Status == FollowUpStepStatus.Scheduled))
            {
                step.DueUtc = DateTime.SpecifyKind(step.DueUtc + paused, DateTimeKind.Utc);
            }
        }

        followUp.StateReason = null;
        followUp.PausedUtc = null;

        if (followUp.GetNextStep() is not { } next)
        {
            Complete(followUp, now);
            TakeOffQueue(followUp);

            return true;
        }

        followUp.State = FollowUpState.Active;
        followUp.Status = LeasedWorkItemStatus.Pending;
        followUp.OwnerToken = null;

        // A step that was being sent when the follow-up was paused may still be on its way: its lease is waited out, so
        // that what became of it is recorded before the queue looks at the follow-up again.
        followUp.NextAttemptUtc = new[] { next.DueUtc, now, followUp.NextAttemptUtc }.Max();

        return true;
    }

    /// <summary>
    /// Cancels an open follow-up and its steps still to come.
    /// </summary>
    public static bool Cancel(FollowUp followUp, string reason, DateTime now)
    {
        if (!followUp.IsOpen)
        {
            return false;
        }

        CancelRest(followUp, reason, now);
        TakeOffQueue(followUp);

        return true;
    }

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

        // The note of a step that was on its way while the person's data was erased would bring some of it back.
        CloseStep(followUp, step, status, followUp.ErasedUtc is null ? result.Note : null, now);

        if (result.Outcome == FollowUpStepOutcome.Stop && followUp.IsOpen)
        {
            CancelRest(followUp, result.Note, now);
        }

        CompleteWhenDone(followUp, now);

        return true;
    }

    /// <summary>
    /// Closes the steps before one that is overdue too, so that they don't go out right after each other: as failed the one
    /// that was tried already, with its error, and as skipped the others.
    /// </summary>
    /// <returns>The closed steps.</returns>
    public static IReadOnlyList<FollowUpStep> CloseStepsBefore(FollowUp followUp, int stepNumber, string note, DateTime now)
    {
        var closed = followUp.Steps.Where(step => step.Status == FollowUpStepStatus.Scheduled && step.Number < stepNumber).ToList();

        foreach (var step in closed)
        {
            // The tries are those of the first of them, and closing it starts them over.
            if (followUp.AttemptCount > 0)
            {
                CloseStep(followUp, step, FollowUpStepStatus.Failed, followUp.LastError, now);
            }
            else
            {
                CloseStep(followUp, step, FollowUpStepStatus.Skipped, note, now);
            }
        }

        return closed;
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

        CloseStep(followUp, step, FollowUpStepStatus.Failed, error, now);
        CompleteWhenDone(followUp, now);

        return step;
    }

    // Leaves the item on the queue: when a step's own result stops the follow-up, the queue still settles the claim.
    private static void CancelRest(FollowUp followUp, string reason, DateTime now)
    {
        foreach (var step in followUp.Steps.Where(step => step.Status == FollowUpStepStatus.Scheduled).ToList())
        {
            CloseStep(followUp, step, FollowUpStepStatus.Canceled, reason, now);
        }

        Close(followUp, FollowUpState.Canceled, reason, now);
    }

    // A paused, canceled or completed follow-up is settled on the queue, so no worker claims it. A worker that is sending
    // a step right now loses its claim; it still records the step (FollowUpStepRunner). When its lease ends is kept in
    // NextAttemptUtc for a resume to wait for.
    private static void TakeOffQueue(FollowUp followUp)
    {
        followUp.Status = LeasedWorkItemStatus.Completed;
        followUp.OwnerToken = null;
    }

    private static void CompleteWhenDone(FollowUp followUp, DateTime now)
    {
        if (followUp.IsOpen && followUp.GetNextStep() is null)
        {
            Complete(followUp, now);
        }
    }

    private static void Complete(FollowUp followUp, DateTime now)
        => Close(followUp, FollowUpState.Completed, reason: null, now);

    private static void CloseStep(FollowUp followUp, FollowUpStep step, FollowUpStepStatus status, string note, DateTime now)
    {
        step.Status = status;
        step.CompletedUtc = now;
        step.Note = note;
        followUp.AttemptCount = 0;
        followUp.LastError = null;
    }

    private static void Close(FollowUp followUp, FollowUpState state, string reason, DateTime now)
    {
        followUp.State = state;
        followUp.StateReason = reason;
        followUp.StateChangedBy = null;
        followUp.PausedUtc = null;
        followUp.ClosedUtc = now;
    }
}
