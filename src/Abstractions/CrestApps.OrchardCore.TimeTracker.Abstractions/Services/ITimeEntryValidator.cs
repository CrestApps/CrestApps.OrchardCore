using CrestApps.OrchardCore.TimeTracker.Models;

namespace CrestApps.OrchardCore.TimeTracker.Services;

/// <summary>
/// Checks one time entry before the time tracker keeps it, whichever page, API or tool it comes from, such as a feature
/// refusing time on a record of its own that no longer takes time (a closed project). The time tracker asks every
/// validator before it adds, inserts, changes or starts an entry.
/// </summary>
public interface ITimeEntryValidator
{
    /// <summary>
    /// Finds why an entry may not be kept as it is.
    /// </summary>
    /// <param name="entry">The entry, as it would be kept.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Why, for the person who tried, or <see langword="null"/> when it may be kept.</returns>
    Task<string> ValidateAsync(TimeEntry entry, CancellationToken cancellationToken = default);
}
