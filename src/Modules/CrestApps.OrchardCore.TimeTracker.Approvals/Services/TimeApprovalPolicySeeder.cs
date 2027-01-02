using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Services;

/// <summary>
/// Adds the approval policy time approvals are submitted under when there is none: the person's manager approves.
/// </summary>
public sealed class TimeApprovalPolicySeeder
{
    private readonly INamedCatalogManager<ApprovalPolicy> _policies;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeApprovalPolicySeeder"/> class.
    /// </summary>
    /// <param name="policies">The approval policies.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TimeApprovalPolicySeeder(INamedCatalogManager<ApprovalPolicy> policies, IStringLocalizer<TimeApprovalPolicySeeder> stringLocalizer)
    {
        _policies = policies;
        S = stringLocalizer;
    }

    /// <summary>
    /// Adds the policy when it is missing.
    /// </summary>
    /// <returns>A task.</returns>
    public async Task SeedAsync()
    {
        if (await _policies.FindByNameAsync(TimeTrackerConstants.ApprovalPolicyName) is not null)
        {
            return;
        }

        var policy = await _policies.NewAsync();

        policy.Name = TimeTrackerConstants.ApprovalPolicyName;
        policy.Title = S["Time approval"];
        policy.Description = S["A person's time for a period is approved before it is billed or paid. Their manager decides; Projects adds the project managers of the period's project tasks."];
        policy.Type = TimeTrackerConstants.ApprovalSubjectKind;
        policy.Stages =
        [
            new ApprovalStage
            {
                Title = S["Manager"],
                RequiredApprovals = 1,
                Approvers =
                [
                    new ApproverRule { Kind = ApproverRuleKinds.Manager },
                    new ApproverRule { Kind = ApproverRuleKinds.Permission, Value = TimeTrackerPermissions.ApproveTime.Name },
                ],
            },
        ];
        policy.RequiredApprovals = 1;
        policy.DueAfterHours = 72;
        await _policies.CreateAsync(policy);
    }
}
