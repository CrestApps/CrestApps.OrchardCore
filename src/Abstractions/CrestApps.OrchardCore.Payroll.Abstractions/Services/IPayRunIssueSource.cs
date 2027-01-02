using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Services;

/// <summary>
/// Finds what is wrong with a pay run that only another feature knows, such as a time sheet nobody approved. Payroll asks
/// every source when it calculates a run, and keeps what they find with the run's own issues: a blocker stops the run from
/// being submitted. Register it with <c>services.AddPayRunIssueSource&lt;T&gt;()</c>.
/// </summary>
public interface IPayRunIssueSource
{
    /// <summary>
    /// Finds the issues of a run.
    /// </summary>
    /// <param name="context">The run and the people it pays.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The issues, each with the person it is about.</returns>
    Task<IReadOnlyList<PayRunIssue>> GetIssuesAsync(PayRunIssueContext context, CancellationToken cancellationToken = default);
}
