using CrestApps.OrchardCore.TimeTracker.Models;

namespace CrestApps.OrchardCore.TimeTracker.Services;

/// <summary>
/// Hears about time approvals after each change is saved, such as to start workflows.
/// </summary>
public interface ITimeApprovalObserver
{
    /// <summary>
    /// Called after an approval changes.
    /// </summary>
    /// <param name="action">What happened: one of <see cref="TimeApprovalActions"/>.</param>
    /// <param name="approval">The approval as it is now.</param>
    /// <param name="actor">Who did it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task OnChangedAsync(string action, TimeApproval approval, string actor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Called after an entry of an approved period is posted: rated, and billed when it has uncovered minutes.
    /// </summary>
    /// <param name="approval">The approval.</param>
    /// <param name="entry">The entry.</param>
    /// <param name="billedMinutes">The minutes billed, 0 when the entry is covered or isn't billable.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task OnEntryPostedAsync(TimeApproval approval, TimeEntry entry, int billedMinutes, CancellationToken cancellationToken = default);
}
