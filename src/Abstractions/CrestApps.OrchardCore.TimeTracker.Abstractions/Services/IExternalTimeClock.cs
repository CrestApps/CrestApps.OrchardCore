using CrestApps.OrchardCore.TimeTracker.Models;

namespace CrestApps.OrchardCore.TimeTracker.Services;

/// <summary>
/// Says when another clock keeps a person's time, such as a time clock that records punches. Their time is then
/// switched and corrected there, not here.
/// </summary>
public interface IExternalTimeClock
{
    /// <summary>
    /// Finds the clock that keeps a person's time.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The clock, or <see langword="null"/> when this clock does not keep their time.</returns>
    Task<ExternalTimeClockInfo> FindAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds a clock by its id.
    /// </summary>
    /// <param name="id">The id kept in <see cref="TimeEntry.ManagedBy"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The clock, or <see langword="null"/> when it isn't this one.</returns>
    Task<ExternalTimeClockInfo> FindByIdAsync(string id, CancellationToken cancellationToken = default);
}
