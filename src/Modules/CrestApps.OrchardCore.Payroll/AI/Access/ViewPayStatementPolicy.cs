using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Payroll.AI.Access;

/// <summary>
/// Checks the permission to view pay runs for the employer of the pay statement a call names, by its number or by its run,
/// as the statement's page does.
/// </summary>
internal sealed class ViewPayStatementPolicy : PayrollToolPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ViewPayStatementPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="scope">Answers which employers a user may act on.</param>
    /// <param name="records">Finds the statement or the run a call names.</param>
    public ViewPayStatementPolicy(
        IAuthorizationService authorizationService,
        IPayrollScopeService scope,
        PayrollAIRecords records)
        : base(authorizationService, scope, records)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => PayrollPermissions.ViewPayRuns;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (PayrollAIToolBase.Read(context.Arguments, "statement") is not { } number)
        {
            return PayrollAIToolBase.Read(context.Arguments, "run") is null
                ? AIToolAccessDecision.Refuse("Say which pay statement: give its number in the statement argument, or the run's number in the run argument with the person.")
                : (await CheckRunAsync(context, cancellationToken)).Decision;
        }

        var statements = await Records.ListStatementsAsync(number, cancellationToken);

        return await AreAllowedAsync(context.User, statements.Select(statement => statement.EmployerId))
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse($"The current user may see no pay statement numbered {number}. A statement gets its number when its run is processed; before that, give the run and the person.");
    }
}
