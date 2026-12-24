using CrestApps.OrchardCore.FollowUps.Models;

namespace CrestApps.OrchardCore.FollowUps.Services;

/// <summary>
/// Hears about the changes to follow-ups: scheduled, a step due, skipped or failed, paused, resumed, canceled and
/// completed.
/// The Follow-ups module starts its workflow events with one; register others with
/// <c>services.AddFollowUpObserver&lt;T&gt;()</c>.
/// </summary>
/// <remarks>
/// Scheduling is told in the caller's unit of work, before it is saved. Every other change is told after it is saved, to
/// each observer in a unit of work of its own that is saved after it: an observer that fails is logged and is not told
/// again. The steps of a kind without a handler are the exception: its observers are what sends them, so they run before the
/// step is recorded, and a failure is retried. An observer that sends says so with <see cref="SendsStepsOf"/>: while none
/// does, the steps of such a kind wait. The retry runs every observer again, so one that fails after it sent, or next
/// to another that sent, repeats a message.
/// </remarks>
public interface IFollowUpObserver
{
    /// <summary>
    /// Gets whether this observer is what sends the steps of a kind without a handler, as the Workflows feature's does. An
    /// observer that only listens doesn't, which is the default.
    /// </summary>
    /// <param name="kind">A kind without a handler.</param>
    /// <returns><see langword="true"/> when it sends the kind's steps.</returns>
    bool SendsStepsOf(FollowUpKind kind) => false;

    /// <summary>
    /// Handles a change.
    /// </summary>
    /// <param name="change">The change.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task.</returns>
    Task OnChangedAsync(FollowUpChange change, CancellationToken cancellationToken = default);
}
