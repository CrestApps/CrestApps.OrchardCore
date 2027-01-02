using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Payroll.AI.Access;

/// <summary>
/// The rule of the tools that void a pay statement or pay one of its payments again: the caller may void the pay statements of
/// the statement's employer.
/// </summary>
internal sealed class VoidPayStatementPolicy : PayrollToolPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="VoidPayStatementPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="scope">The employers a user works for.</param>
    /// <param name="records">The records of payroll.</param>
    public VoidPayStatementPolicy(
        IAuthorizationService authorizationService,
        IPayrollScopeService scope,
        PayrollAIRecords records)
        : base(authorizationService, scope, records)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => PayrollPermissions.VoidPayStatements;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (PayrollAIToolBase.Read(context.Arguments, "statement") is not { } number)
        {
            return AIToolAccessDecision.Refuse("The statement argument is required: say which pay statement, by its number.");
        }

        var statements = await Records.ListStatementsAsync(number, cancellationToken);

        return await AreAllowedAsync(context.User, statements.Select(statement => statement.EmployerId))
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse($"The current user may void no pay statement numbered {number}. getPayRun shows the number of each person's statement once the run is processed.");
    }
}
