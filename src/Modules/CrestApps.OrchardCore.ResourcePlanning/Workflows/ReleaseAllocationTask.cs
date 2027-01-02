using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.ResourcePlanning.Workflows;

/// <summary>
/// Releases an allocation: its hours no longer count as booked.
/// </summary>
public sealed class ReleaseAllocationTask : ResourcePlanningTaskActivity<ReleaseAllocationTask>
{
    private readonly IAllocationService _allocations;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReleaseAllocationTask"/> class.
    /// </summary>
    public ReleaseAllocationTask(IAllocationService allocations, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<ReleaseAllocationTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _allocations = allocations;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Release Allocation"];

    /// <summary>Gets or sets the allocation, by id (Liquid).</summary>
    public string Allocation { get => GetProperty<string>(); set => SetProperty(value); }

    /// <summary>Gets or sets why (Liquid).</summary>
    public string Reason { get => GetProperty<string>(); set => SetProperty(value); }

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var id = await EvaluateAsync(Allocation, workflowContext);

        if (await _allocations.FindAsync(id) is null)
        {
            return Outcome("NotFound");
        }

        var result = await _allocations.ReleaseAsync(id, await EvaluateAsync(Reason, workflowContext), actor: null);

        workflowContext.LastResult = id;

        return Outcome(result.Succeeded ? "Done" : "Refused");
    }
}
