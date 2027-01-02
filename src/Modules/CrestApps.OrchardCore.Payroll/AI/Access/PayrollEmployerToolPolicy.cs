using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.Payroll.AI.Access;

/// <summary>
/// Checks a payroll permission for the employer a call names. A call that names none is about the employers the caller has
/// the permission for, and the tool looks at no other.
/// </summary>
internal abstract class PayrollEmployerToolPolicy : PayrollToolPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PayrollEmployerToolPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="scope">Answers which employers a user may act on.</param>
    /// <param name="records">Finds the employer a call names.</param>
    protected PayrollEmployerToolPolicy(
        IAuthorizationService authorizationService,
        IPayrollScopeService scope,
        PayrollAIRecords records)
        : base(authorizationService, scope, records)
    {
    }

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var employers = await Records.ListEmployersAsync(context.User, Permission, cancellationToken);

        if (employers.Count == 0)
        {
            if (!await Records.HasEmployersAsync(cancellationToken))
            {
                return AIToolAccessDecision.Refuse($"No employer is set up on this site yet, so there is nothing to show. It is set up in the admin under 'Payroll' > 'Management' > '{Records.EmployersMenuItem}'.");
            }

            return AIToolAccessDecision.Refuse($"It needs the '{Permission.Name}' permission for an employer, which the current user does not have.");
        }

        return PayrollAIToolBase.Read(context.Arguments, "employer") is not { } text || PayrollAIRecords.FindEmployer(employers, text) is not null
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse($"The current user may use no employer called '{text}'. They may use: {string.Join(", ", employers.Select(employer => employer.Name))}.");
    }
}
