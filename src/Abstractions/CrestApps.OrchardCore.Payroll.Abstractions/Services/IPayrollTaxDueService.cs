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
    /// Tells the people who manage each employer's filings what is due in the next days. Each deposit and form is told
    /// once.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many notices were sent.</returns>
    Task<int> NotifyAsync(CancellationToken cancellationToken = default);
}
