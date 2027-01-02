using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Services;

/// <summary>
/// The payroll tax calendar: the deposits an employer still has to make and the forms it still has to file, with their
/// due dates. Nothing is paid or filed.
/// </summary>
public interface IPayrollTaxDueService
{
    /// <summary>
    /// Lists what is due from an employer in a span of days.
    /// </summary>
    /// <param name="employer">The employer.</param>
    /// <param name="from">The first day.</param>
    /// <param name="to">The last day.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What is due, by day.</returns>
    Task<IReadOnlyList<PayrollTaxDue>> ListAsync(Employer employer, DateOnly from, DateOnly to, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets whether the calendar expects a form from an employer for a quarter: a form may be for some quarters, or for
    /// employers that deposit on some schedules, only.
    /// </summary>
    /// <param name="employer">The employer.</param>
    /// <param name="form">The form.</param>
    /// <param name="quarter">The quarter, 1 to 4, or 0 for a yearly form.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether it does.</returns>
    Task<bool> ExpectsAsync(Employer employer, IPayrollFilingForm form, int quarter, CancellationToken cancellationToken = default);
}
