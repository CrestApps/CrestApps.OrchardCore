using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Payroll.AI.Access;

/// <summary>
/// Checks the permission to view pay runs for the employer of the run a call names, as the pay run's page does. It can be
/// granted for one employer.
/// </summary>
internal sealed class ViewPayRunPolicy : AIToolPermissionPolicy
{
    private readonly PayRunStore _runs;
    private readonly IPayrollScopeService _scope;

    /// <summary>
    /// Initializes a new instance of the <see cref="ViewPayRunPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="runs">The pay runs.</param>
    /// <param name="scope">Answers which employers a user may act on.</param>
    public ViewPayRunPolicy(
        IAuthorizationService authorizationService,
        PayRunStore runs,
        IPayrollScopeService scope)
        : base(authorizationService)
    {
        _runs = runs;
        _scope = scope;
    }

    /// <inheritdoc/>
    public override Permission Permission => PayrollPermissions.ViewPayRuns;

    /// <summary>
    /// Determines whether a user may pick the tool: they may view the pay runs of at least one employer.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return !(await _scope.GetScopeAsync(user, Permission)).IsEmpty;
    }

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (PayrollAIToolBase.Read(context.Arguments, "run") is not { } number)
        {
            return AIToolAccessDecision.Refuse("The run argument is required: say which pay run, by its number.");
        }

        var runs = await _runs.ListAsync(index => index.Number == number, cancellationToken);
        var isAuthorized = runs.Count > 0;

        // The tool takes the first run with the number. Should two employers share one, the caller needs to see both.
        foreach (var run in runs)
        {
            isAuthorized = isAuthorized && await _scope.AuthorizeAsync(context.User, Permission, run.EmployerId);
        }

        return isAuthorized
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse($"The current user may see no pay run numbered {number}. Give the number the pay runs page shows.");
    }
}
