using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Rates.Workflows;

/// <summary>
/// Turns a work role on or off.
/// </summary>
public sealed class SetWorkRoleActiveTask : RatesTaskActivity<SetWorkRoleActiveTask>
{
    private readonly IWorkRoleManager _workRoles;

    /// <summary>
    /// Initializes a new instance of the <see cref="SetWorkRoleActiveTask"/> class.
    /// </summary>
    public SetWorkRoleActiveTask(IWorkRoleManager workRoles, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<SetWorkRoleActiveTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _workRoles = workRoles;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Set Work Role Active"];

    /// <summary>
    /// Gets or sets the work role, by id or code (Liquid).
    /// </summary>
    public string WorkRole
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets whether the role is to be on: <c>true</c> or <c>false</c> (Liquid).
    /// </summary>
    public string Active
    {
        get => GetProperty(() => "true");
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["NotFound"])];

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var key = await EvaluateAsync(WorkRole, workflowContext);
        var role = string.IsNullOrEmpty(key) ? null : await _workRoles.FindByIdAsync(key) ?? await _workRoles.FindByCodeAsync(key);

        if (role is null)
        {
            return Outcome("NotFound");
        }

        role.Active = !bool.TryParse(await EvaluateAsync(Active, workflowContext), out var active) || active;
        await _workRoles.UpdateAsync(role);
        workflowContext.LastResult = role.ItemId;

        return Outcome("Done");
    }
}
