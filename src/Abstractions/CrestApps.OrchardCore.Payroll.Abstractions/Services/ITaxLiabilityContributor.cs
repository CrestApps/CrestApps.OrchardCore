using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Services;

/// <summary>
/// Adds taxes an employer owes that no pay statement has a line for, such as a yearly credit reduction, to the liability
/// periods.
/// </summary>
public interface ITaxLiabilityContributor
{
    /// <summary>
    /// Lists the taxes owed on days in a span.
    /// </summary>
    /// <param name="employer">The employer.</param>
    /// <param name="from">The first day.</param>
    /// <param name="to">The last day.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The taxes.</returns>
    Task<IReadOnlyList<AddedTaxLiability>> ListAsync(Employer employer, DateOnly from, DateOnly to, CancellationToken cancellationToken = default);
}
