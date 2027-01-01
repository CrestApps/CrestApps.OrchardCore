using CrestApps.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Services;

/// <summary>
/// Manages garnishment orders.
/// </summary>
public interface IGarnishmentOrderManager : ICatalogManager<GarnishmentOrder>
{
    /// <summary>
    /// Lists the orders of a pay profile.
    /// </summary>
    /// <param name="profileId">The pay profile.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The orders.</returns>
    Task<IReadOnlyList<GarnishmentOrder>> ListByProfileAsync(string profileId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the orders of some employers, or of all when <paramref name="employerIds"/> is <see langword="null"/>.
    /// </summary>
    /// <param name="employerIds">The employers, or <see langword="null"/> for every one.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The orders.</returns>
    Task<IReadOnlyList<GarnishmentOrder>> ListByEmployersAsync(IReadOnlyCollection<string> employerIds, CancellationToken cancellationToken = default);
}
