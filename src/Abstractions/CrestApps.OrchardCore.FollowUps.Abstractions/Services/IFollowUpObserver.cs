using CrestApps.OrchardCore.FollowUps.Models;

namespace CrestApps.OrchardCore.FollowUps.Services;

/// <summary>
/// Hears about the changes to follow-ups: scheduled, a step due, skipped or failed, paused, resumed, canceled and
/// completed.
/// The Follow-ups module starts its workflow events with one; register others with
/// <c>services.AddFollowUpObserver&lt;T&gt;()</c>.
/// </summary>
/// <remarks>
/// A change someone makes through <see cref="IFollowUpService"/> is told in that caller's unit of work, before it is
/// saved. A change the queue makes is told after it is saved, to each observer in a unit of work of its own that is saved
/// after it: an observer that fails is logged and is not told again. The steps of a kind without a handler are the
/// exception: its observers are what sends them, so they run before the step is recorded, and a failure is retried.
/// </remarks>
public interface IFollowUpObserver
{
    /// <summary>
    /// Handles a change.
    /// </summary>
    /// <param name="change">The change.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task.</returns>
    Task OnChangedAsync(FollowUpChange change, CancellationToken cancellationToken = default);
}
