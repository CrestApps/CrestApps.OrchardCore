using CrestApps.OrchardCore.Workforce.Models;

namespace CrestApps.OrchardCore.Workforce.Services;

/// <summary>
/// Hears about timesheets after a decision is saved, such as Time Tracker approving the same period of the worker's time
/// when their timesheet is approved.
/// </summary>
public interface ITimesheetObserver
{
    /// <summary>
    /// Called after a timesheet is approved.
    /// </summary>
    /// <param name="timesheet">The approved timesheet.</param>
    /// <param name="actor">Who approved it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task ApprovedAsync(Timesheet timesheet, string actor, CancellationToken cancellationToken = default);
}
