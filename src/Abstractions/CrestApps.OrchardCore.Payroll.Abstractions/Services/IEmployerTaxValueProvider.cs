using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Payroll.Services;

/// <summary>
/// Gives values of an employer's own for taxes that a country pack works out from more than an assigned rate, such as a
/// levy with a yearly exemption. A value under the employer's Assigned rates (<see cref="Employer.TaxValues"/>) comes
/// before a provider's.
/// </summary>
public interface IEmployerTaxValueProvider
{
    /// <summary>
    /// Gets the values in effect on a day.
    /// </summary>
    /// <param name="employer">The employer.</param>
    /// <param name="day">The pay date.</param>
    /// <returns>The values, one for each tax.</returns>
    IEnumerable<IncomeTaxPayerValue> List(Employer employer, DateOnly day);
}
