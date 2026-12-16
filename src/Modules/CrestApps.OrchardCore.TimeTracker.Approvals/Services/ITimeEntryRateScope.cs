using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.TimeTracker.Models;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Services;

/// <summary>
/// Adds the rate card scope of the record an entry is logged on to the request that prices it at posting, such as the
/// project of a project task, so that record's rate cards price the time.
/// </summary>
internal interface ITimeEntryRateScope
{
    /// <summary>
    /// Adds the entry's scope to the request, when the entry is logged on a record this scope knows.
    /// </summary>
    /// <param name="entry">The entry being posted.</param>
    /// <param name="request">The request that prices it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    Task ApplyAsync(TimeEntry entry, RateRequest request, CancellationToken cancellationToken = default);
}
