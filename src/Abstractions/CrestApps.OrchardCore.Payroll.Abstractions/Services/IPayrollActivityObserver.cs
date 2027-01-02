namespace CrestApps.OrchardCore.Payroll.Services;

/// <summary>
/// Hears what people do to payroll's tax records that no other observer tells: amounts typed on a filing, records of
/// employment, reports of new hires and the agencies' file schemas. The Audit Trail is told through it.
/// </summary>
public interface IPayrollActivityObserver
{
    /// <summary>
    /// Called once the change is saved in the session, before it is committed.
    /// </summary>
    /// <param name="activity">What was done.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task DoneAsync(PayrollActivity activity, CancellationToken cancellationToken = default);
}
