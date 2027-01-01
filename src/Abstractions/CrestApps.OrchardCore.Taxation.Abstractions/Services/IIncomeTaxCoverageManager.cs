using CrestApps.Core.Services;
using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Taxation.Services;

/// <summary>
/// Manages the taxes a site is expected to have rules for, so their handlers run.
/// </summary>
public interface IIncomeTaxCoverageManager : ICatalogManager<IncomeTaxCoverage>
{
    /// <summary>
    /// Lists every tax.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The taxes.</returns>
    Task<IReadOnlyList<IncomeTaxCoverage>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds a tax by its code.
    /// </summary>
    /// <param name="taxCode">The code, such as US-FIT.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The tax, or <see langword="null"/>.</returns>
    Task<IncomeTaxCoverage> FindByTaxCodeAsync(string taxCode, CancellationToken cancellationToken = default);
}
