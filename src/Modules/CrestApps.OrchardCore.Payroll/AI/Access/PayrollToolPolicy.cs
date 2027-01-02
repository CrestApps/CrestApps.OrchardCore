using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.Payroll.AI.Access;

/// <summary>
/// Checks a payroll permission for the employer of the record a call names, as the record's page does. Every payroll
/// permission can be granted for one employer.
/// </summary>
internal abstract class PayrollToolPolicy : AIToolPermissionPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PayrollToolPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="scope">Answers which employers a user may act on.</param>
    /// <param name="records">Finds the record a call names.</param>
    protected PayrollToolPolicy(
        IAuthorizationService authorizationService,
        IPayrollScopeService scope,
        PayrollAIRecords records)
        : base(authorizationService)
    {
        Scope = scope;
        Records = records;
    }

    /// <summary>
    /// Gets what answers which employers a user may act on.
    /// </summary>
    protected IPayrollScopeService Scope { get; }

    /// <summary>
    /// Gets what finds the record a call names.
    /// </summary>
    protected PayrollAIRecords Records { get; }

    /// <summary>
    /// Determines whether a user may pick the tool: they have the permission for at least one employer.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return !(await Scope.GetScopeAsync(user, Permission)).IsEmpty;
    }

    /// <summary>
    /// Checks the run the 'run' argument names.
    /// </summary>
    /// <param name="context">The call.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The decision, with the run when the call may go on.</returns>
    protected async Task<(AIToolAccessDecision Decision, PayRun Run)> CheckRunAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        if (PayrollAIToolBase.Read(context.Arguments, "run") is not { } number)
        {
            return (AIToolAccessDecision.Refuse("The run argument is required: say which pay run, by its number."), null);
        }

        var runs = await Records.ListRunsAsync(number, cancellationToken);

        // The tool takes the first run with the number. Should two employers share one, the caller needs the permission for
        // both.
        return await AreAllowedAsync(context.User, runs.Select(run => run.EmployerId))
            ? (AIToolAccessDecision.Allow(), runs[0])
            : (AIToolAccessDecision.Refuse(DescribeMissingRun(number)), null);
    }

    /// <summary>
    /// Says that the caller may not use a run with a number, in the same words when there is none.
    /// </summary>
    /// <param name="number">The number.</param>
    /// <returns>The reason.</returns>
    protected virtual string DescribeMissingRun(string number)
        => $"The current user may see no pay run numbered {number}. Give the number the pay runs page shows.";

    /// <summary>
    /// Checks the permission for the employers of every record a call can mean.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="employerIds">The employers.</param>
    /// <returns><see langword="true"/> when there is at least one and the user has the permission for all of them.</returns>
    protected async Task<bool> AreAllowedAsync(ClaimsPrincipal user, IEnumerable<string> employerIds)
    {
        var any = false;

        foreach (var employerId in employerIds.Distinct(StringComparer.Ordinal))
        {
            if (!await Scope.AuthorizeAsync(user, Permission, employerId))
            {
                return false;
            }

            any = true;
        }

        return any;
    }
}
