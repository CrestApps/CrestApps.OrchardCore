using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.AccountingSync.Services;

/// <summary>
/// Knows which invoice lines bill prepaid revenue (a block of hours, a retainer, a top-up) and how much of it was used in
/// each period. The accounting sync posts prepaid lines to the deferred revenue item and exports the usage of each ended
/// period once, so finance can release the revenue in the accounting package; the site recognizes no revenue itself.
/// The module that bills prepaid work registers one with <c>AddPrepaidRevenueSource</c>.
/// </summary>
public interface IPrepaidRevenueSource
{
    /// <summary>
    /// Returns whether an invoice line bills prepaid revenue.
    /// </summary>
    /// <param name="invoice">The invoice.</param>
    /// <param name="line">The line.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Whether the line's revenue is deferred.</returns>
    Task<bool> IsPrepaidAsync(Invoice invoice, DocumentLine line, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the usage of prepaid entitlements in the periods that ended between two days, one item per entitlement and
    /// period.
    /// </summary>
    /// <param name="from">The first day a listed period may end on.</param>
    /// <param name="to">The last day a listed period may end on.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The usage.</returns>
    Task<IReadOnlyList<PrepaidUsage>> ListUsageAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default);
}
