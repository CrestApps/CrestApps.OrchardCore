using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Payroll.AI.Access;

/// <summary>
/// Checks the permission to prepare pay runs for the employer of the run a call names, as the buttons of the pay run's
/// page do.
/// </summary>
internal sealed class PreparePayRunPolicy : PayrollToolPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PreparePayRunPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="scope">Answers which employers a user may act on.</param>
    /// <param name="records">Finds the run a call names.</param>
    public PreparePayRunPolicy(
        IAuthorizationService authorizationService,
        IPayrollScopeService scope,
        PayrollAIRecords records)
        : base(authorizationService, scope, records)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => PayrollPermissions.PreparePayRuns;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        return (await CheckRunAsync(context, cancellationToken)).Decision;
    }

    /// <inheritdoc/>
    protected override string DescribeMissingRun(string number)
        => $"The current user may prepare no pay run numbered {number}. Give the number the pay runs page shows.";
}
