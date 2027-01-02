using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TimeTracker.Models;

namespace CrestApps.OrchardCore.TimeTracker.Services;

/// <summary>
/// Says how much of the time charged to a kind of record it covers, such as Agreements for <c>Agreement</c>. Posting asks
/// the provider of an entry's <see cref="TimeEntry.ChargedTo"/> kind; time charged to a kind without one is billed in
/// full.
/// </summary>
public interface ITimeChargeCoverageProvider
{
    /// <summary>
    /// Gets the record kind it covers, such as <c>Agreement</c>.
    /// </summary>
    string RecordKind { get; }

    /// <summary>
    /// Finds the cover of the billable entries of a period charged to one record.
    /// </summary>
    /// <param name="chargedTo">The record.</param>
    /// <param name="entries">The billable entries charged to it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The cover, or <see langword="null"/> when the record doesn't exist.</returns>
    Task<TimeChargeCoverage> GetCoverageAsync(RecordRef chargedTo, IReadOnlyList<TimeEntry> entries, CancellationToken cancellationToken = default);
}
