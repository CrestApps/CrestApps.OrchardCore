using CrestApps.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Services;

/// <summary>
/// Manages the agencies payroll taxes are paid to and their deposit rules. A jurisdiction with no agency follows the
/// general meaning of its deposit schedule.
/// </summary>
public interface ITaxAgencyManager : ICatalogManager<TaxAgency>
{
    /// <summary>
    /// Lists the agencies with the holidays they follow. They are copies: an employer's own rules can be set on them
    /// (<see cref="IEmployerTaxAgencyConfigurator"/>), and no record changes.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The agencies.</returns>
    Task<IReadOnlyList<TaxAgency>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the agency that takes a jurisdiction's taxes of a group, as <see cref="ListAsync"/> gives it.
    /// </summary>
    /// <param name="jurisdiction">The jurisdiction, such as US.</param>
    /// <param name="group">The group (<see cref="TaxLiabilityGroups"/>).</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The agency, or <see langword="null"/>.</returns>
    Task<TaxAgency> FindAsync(string jurisdiction, string group, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the agencies that take a levy only the employer pays (<see cref="TaxAgency.EmployerLevy"/>), a few a country.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The agencies, by name.</returns>
    Task<IReadOnlyList<TaxAgency>> ListLeviesAsync(CancellationToken cancellationToken = default);
}
