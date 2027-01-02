using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Payroll.AI.Access;

/// <summary>
/// The rule of the tool that removes an input: the caller may prepare the pay runs of the run's employer, and may change the
/// pay of the person the input is for.
/// </summary>
internal sealed class DeletePayRunInputPolicy : PayrollToolPolicy
{
    private readonly IPayProfileService _profiles;
    private readonly IPayRunInputManager _inputs;

    /// <summary>
    /// Initializes a new instance of the <see cref="DeletePayRunInputPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="scope">The employers a user works for.</param>
    /// <param name="records">The records of payroll.</param>
    /// <param name="profiles">The service that knows whose pay a user may change.</param>
    /// <param name="inputs">The pay run inputs.</param>
    public DeletePayRunInputPolicy(
        IAuthorizationService authorizationService,
        IPayrollScopeService scope,
        PayrollAIRecords records,
        IPayProfileService profiles,
        IPayRunInputManager inputs)
        : base(authorizationService, scope, records)
    {
        _profiles = profiles;
        _inputs = inputs;
    }

    /// <inheritdoc/>
    public override Permission Permission => PayrollPermissions.PreparePayRuns;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var (decision, run) = await CheckRunAsync(context, cancellationToken);

        if (!decision.IsAllowed)
        {
            return decision;
        }

        var inputId = PayrollAIToolBase.Read(context.Arguments, "input");
        var input = inputId is null ? null : (await _inputs.ListByRunAsync(run.ItemId, cancellationToken)).FirstOrDefault(entry => entry.ItemId == inputId);

        // The tool says so when the run has no such input, and removes nothing.
        return input is null || await _profiles.MayChangePayOfAsync(context.User, input.StaffMemberId, cancellationToken)
            ? decision
            : AIToolAccessDecision.Refuse("The current user may not change the pay of that person. Nobody changes their own pay, unless the payroll settings allow it.");
    }

    /// <inheritdoc/>
    protected override string DescribeMissingRun(string number)
        => $"The current user may prepare no pay run numbered {number}. Give the number the pay runs page shows.";
}
