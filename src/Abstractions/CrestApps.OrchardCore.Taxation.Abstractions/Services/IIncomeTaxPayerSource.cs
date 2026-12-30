using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Taxation.Services;

/// <summary>
/// Knows who pays income on this site and counts on its income tax rules, such as Payroll's employers. A module that
/// pays income registers one, so the people who manage the rules hear in time that a rule somebody needs ends.
/// </summary>
public interface IIncomeTaxPayerSource
{
    /// <summary>
    /// Gets whether a payer needs a rule's tax worked out here for income paid on a day: it is registered where the tax
    /// is collected, and hasn't recorded that the tax is worked out elsewhere.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <param name="payDate">The day the income is paid.</param>
    /// <param name="cancellationToken">The token to cancel with.</param>
    /// <returns>Whether one does.</returns>
    Task<bool> NeedsAsync(IncomeTaxRule rule, DateOnly payDate, CancellationToken cancellationToken = default);
}
