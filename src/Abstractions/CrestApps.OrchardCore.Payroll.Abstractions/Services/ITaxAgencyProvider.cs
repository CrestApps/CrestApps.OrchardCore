using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Services;

/// <summary>
/// Gives the agencies of a country and their deposit rules. A country pack registers one; a jurisdiction with no agency
/// follows the general meaning of its deposit schedule.
/// </summary>
public interface ITaxAgencyProvider
{
    /// <summary>
    /// Lists the agencies.
    /// </summary>
    /// <returns>The agencies.</returns>
    IReadOnlyList<TaxAgency> List();
}
