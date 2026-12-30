using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Services;

/// <summary>
/// Gives the agencies what an employer entered of their deposit rules, such as the public holidays an agency follows or
/// the amounts its schedules start at, where the rules can't ship.
/// </summary>
public interface IEmployerTaxAgencyConfigurator
{
    /// <summary>
    /// Sets the agencies' rules for an employer. It is called each time an employer's liabilities are worked out, with the
    /// agencies the last employer's settings were given to, so it sets every value it may have set before.
    /// </summary>
    /// <param name="employer">The employer.</param>
    /// <param name="agencies">The agencies of this scope. Only change those of your own <see cref="ITaxAgencyProvider"/>.</param>
    void Configure(Employer employer, IReadOnlyList<TaxAgency> agencies);
}
