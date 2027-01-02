using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TimeTracker.Models;

namespace CrestApps.OrchardCore.TimeTracker.Services;

/// <summary>
/// Says which customer time logged on a record is billed to when it is charged to nothing, such as a ticket's account.
/// </summary>
public interface ITimeEntryPartyResolver
{
    /// <summary>
    /// Finds the customer of an entry.
    /// </summary>
    /// <param name="entry">The entry, with its source and source ref.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The customer, as a record such as <c>Account:{id}</c>, or an empty reference.</returns>
    Task<RecordRef> ResolveAsync(TimeEntry entry, CancellationToken cancellationToken = default);
}
