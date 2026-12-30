using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Services;

/// <summary>
/// Adds to a filing after its form is worked out: a schedule that goes with the form, or a note. It is called for every
/// form, each time a draft is prepared, and leaves the ones it isn't about alone.
/// </summary>
public interface IPayrollFilingContributor
{
    /// <summary>
    /// Adds to a filing.
    /// </summary>
    /// <param name="context">The filing, its boxes filled, and what it was prepared from.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task ContributeAsync(PayrollFilingContext context, CancellationToken cancellationToken = default);
}
