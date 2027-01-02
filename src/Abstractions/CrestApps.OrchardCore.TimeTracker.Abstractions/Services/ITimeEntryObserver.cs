using CrestApps.OrchardCore.TimeTracker.Models;

namespace CrestApps.OrchardCore.TimeTracker.Services;

/// <summary>
/// Hears about every change to a time entry after it is made, such as to record it in the Audit Trail.
/// </summary>
public interface ITimeEntryObserver
{
    /// <summary>
    /// Called after a change.
    /// </summary>
    /// <param name="kind">What happened.</param>
    /// <param name="entry">The entry as it is now (as it was, when deleted).</param>
    /// <param name="before">What it was before an edit, as text, or <see langword="null"/>.</param>
    /// <param name="actor">Who did it.</param>
    /// <param name="reason">Why, if given.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task OnChangedAsync(TimeEntryChangeKind kind, TimeEntry entry, string before, string actor, string reason, CancellationToken cancellationToken = default);
}
