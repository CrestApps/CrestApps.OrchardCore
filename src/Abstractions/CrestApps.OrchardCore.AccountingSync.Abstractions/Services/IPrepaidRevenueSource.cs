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

/// <summary>
/// The usage of one prepaid entitlement in one ended period, valued at what the customer prepaid for it.
/// </summary>
public sealed class PrepaidUsage
{
    /// <summary>
    /// Gets or sets the key of the usage, unique per entitlement and period, such as
    /// <c>{agreementId}:{entitlementId}:{periodStart}</c>.
    /// </summary>
    public string Key { get; set; }

    /// <summary>
    /// Gets or sets the agreement's id.
    /// </summary>
    public string AgreementId { get; set; }

    /// <summary>
    /// Gets or sets the agreement's number.
    /// </summary>
    public string AgreementNumber { get; set; }

    /// <summary>
    /// Gets or sets the party billed for the agreement, such as <c>Account:{id}</c>.
    /// </summary>
    public string PartyId { get; set; }

    /// <summary>
    /// Gets or sets the entitlement's name.
    /// </summary>
    public string EntitlementName { get; set; }

    /// <summary>
    /// Gets or sets the first day of the period.
    /// </summary>
    public DateOnly PeriodStart { get; set; }

    /// <summary>
    /// Gets or sets the last day of the period.
    /// </summary>
    public DateOnly PeriodEnd { get; set; }

    /// <summary>
    /// Gets or sets the prepaid units used in the period (hours, incidents or money).
    /// </summary>
    public decimal Used { get; set; }

    /// <summary>
    /// Gets or sets the prepaid units that expired unused at the end of the period.
    /// </summary>
    public decimal Expired { get; set; }

    /// <summary>
    /// Gets or sets the unit of <see cref="Used"/> and <see cref="Expired"/>, such as <c>Hours</c>.
    /// </summary>
    public string Unit { get; set; }

    /// <summary>
    /// Gets or sets the currency of <see cref="Amount"/>.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets the prepaid revenue the used and expired units stand for, to release from deferred revenue.
    /// </summary>
    public decimal Amount { get; set; }
}
