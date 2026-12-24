using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// Tells that work is paid for in another way, such as by the agreement it was charged to. Every registered one is asked
/// about each item of every billable source, and work that one of them covers is neither offered nor put on an invoice.
/// </summary>
public interface IBillableCoverage
{
    /// <summary>
    /// Tells whether an item is paid for in another way.
    /// </summary>
    /// <param name="candidate">The item.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether it is.</returns>
    Task<bool> IsCoveredAsync(BillableCandidate candidate, CancellationToken cancellationToken = default);
}
