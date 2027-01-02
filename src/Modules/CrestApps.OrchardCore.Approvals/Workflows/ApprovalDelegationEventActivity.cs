using System.Globalization;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;

namespace CrestApps.OrchardCore.Approvals.Workflows;

/// <summary>
/// A workflow event about approval delegations. Input: DelegationId, DelegatorUserId, DelegatorName, DelegateUserId,
/// DelegateName, StartsOn and EndsOn (yyyy-MM-dd), Types (comma separated) and Note.
/// </summary>
public abstract class ApprovalDelegationEventActivity : EventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ApprovalDelegationEventActivity"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    protected ApprovalDelegationEventActivity(IStringLocalizer stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the string localizer.
    /// </summary>
    protected IStringLocalizer S { get; }

    /// <inheritdoc />
    public override LocalizedString Category => S["Approvals"];

    /// <inheritdoc />
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"])];

    /// <inheritdoc />
    public override ActivityExecutionResult Resume(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => Outcome("Done");

    /// <summary>
    /// Gets the input a delegation event starts with.
    /// </summary>
    /// <param name="delegation">The delegation.</param>
    /// <returns>The input.</returns>
    public static Dictionary<string, object> Input(ApprovalDelegation delegation)
        => new()
        {
            ["DelegationId"] = delegation.ItemId,
            ["DelegatorUserId"] = delegation.DelegatorUserId,
            ["DelegatorName"] = delegation.DelegatorName,
            ["DelegateUserId"] = delegation.DelegateUserId,
            ["DelegateName"] = delegation.DelegateName,
            ["StartsOn"] = delegation.StartsOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["EndsOn"] = delegation.EndsOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["Types"] = string.Join(",", delegation.Types ?? []),
            ["Note"] = delegation.Note,
        };
}
