namespace CrestApps.OrchardCore.Payroll.Services;

/// <summary>
/// Tells people about the payroll taxes and forms that are due soon.
/// </summary>
public interface IPayrollTaxDueNotifier
{
    /// <summary>
    /// Tells the people who manage each employer's filings what is due in the next days. Each deposit and form is told
    /// once.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many notices were sent.</returns>
    Task<int> NotifyAsync(CancellationToken cancellationToken = default);
}
