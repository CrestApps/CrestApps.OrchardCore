using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Payroll.AI.Access;

/// <summary>
/// Checks what the pay run's page checks before it takes an input: the caller may prepare the pay runs of the run's
/// employer, and may change the pay of the person, which nobody does for themselves unless the settings allow it.
/// </summary>
internal sealed class AddPayRunInputPolicy : PayrollToolPolicy
{
    private readonly IPayProfileService _profiles;

    /// <summary>
    /// Initializes a new instance of the <see cref="AddPayRunInputPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="scope">Answers which employers a user may act on.</param>
    /// <param name="records">Finds the run and the person a call names.</param>
    /// <param name="profiles">Answers whose pay a user may change.</param>
    public AddPayRunInputPolicy(
        IAuthorizationService authorizationService,
        IPayrollScopeService scope,
        PayrollAIRecords records,
        IPayProfileService profiles)
        : base(authorizationService, scope, records)
    {
        _profiles = profiles;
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

        if (PayrollAIToolBase.Read(context.Arguments, "person") is not { } text)
        {
            return AIToolAccessDecision.Refuse("The person argument is required: say whose pay it is, by full name or employee number.");
        }

        var people = PayrollAIRecords.FindPeople(await Records.ListPeopleAsync([run.EmployerId], cancellationToken), text);

        foreach (var person in people)
        {
            if (!await _profiles.MayChangePayOfAsync(context.User, person.Profile.StaffMemberId, cancellationToken))
            {
                return AIToolAccessDecision.Refuse($"The current user may not change the pay of {person.Name}. Nobody enters their own pay, unless the payroll settings allow it.");
            }
        }

        // The tool says so when nobody or more than one person fits, and adds nothing.
        return decision;
    }

    /// <inheritdoc/>
    protected override string DescribeMissingRun(string number)
        => $"The current user may prepare no pay run numbered {number}. Give the number the pay runs page shows.";
}
