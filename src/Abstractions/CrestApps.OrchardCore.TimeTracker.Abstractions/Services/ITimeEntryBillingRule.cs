using CrestApps.OrchardCore.TimeTracker.Models;

namespace CrestApps.OrchardCore.TimeTracker.Services;

/// <summary>
/// Says whether the record time is logged on lets that time be billed, such as a ticket marked no charge or not
/// billable. Posting asks every rule about each billable-stage entry; time any rule refuses is neither rated, counted
/// against an agreement's cover nor billed. Register one with <c>services.AddTimeEntryBillingRule&lt;T&gt;()</c>.
/// </summary>
public interface ITimeEntryBillingRule
{
    /// <summary>
    /// Gets whether an entry may be billed.
    /// </summary>
    /// <param name="entry">The entry, with its source and source ref.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="false"/> when the record it is logged on is not billed; otherwise
    /// <see langword="true"/>, also for an entry this rule doesn't know.</returns>
    Task<bool> IsBillableAsync(TimeEntry entry, CancellationToken cancellationToken = default);
}
