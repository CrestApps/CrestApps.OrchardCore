using CrestApps.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Services;

/// <summary>
/// Manages the limits of garnishment orders.
/// </summary>
public interface IGarnishmentLimitManager : ICatalogManager<GarnishmentLimit>
{
    /// <summary>
    /// Lists every limit.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The limits.</returns>
    Task<IReadOnlyList<GarnishmentLimit>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the limit of an order: the one of its kind in effect on its first day, or the latest one while the order has
    /// no first day.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The limit, or <see langword="null"/> when none is on record.</returns>
    Task<GarnishmentLimit> FindForAsync(GarnishmentOrder order, CancellationToken cancellationToken = default);
}
