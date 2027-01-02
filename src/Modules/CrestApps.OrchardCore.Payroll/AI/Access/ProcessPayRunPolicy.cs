using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Payroll.AI.Access;

/// <summary>
/// The rule of the tool that pays a pay run: the caller may process the pay runs of the run's employer, as its page asks.
/// </summary>
internal sealed class ProcessPayRunPolicy : PayrollToolPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ProcessPayRunPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="scope">The employers a user works for.</param>
    /// <param name="records">The records of payroll.</param>
    public ProcessPayRunPolicy(
        IAuthorizationService authorizationService,
        IPayrollScopeService scope,
        PayrollAIRecords records)
        : base(authorizationService, scope, records)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => PayrollPermissions.ProcessPayRuns;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        return (await CheckRunAsync(context, cancellationToken)).Decision;
    }

    /// <inheritdoc/>
    protected override string DescribeMissingRun(string number)
        => $"The current user may process no pay run numbered {number}. Give the number the pay runs page shows.";
}
