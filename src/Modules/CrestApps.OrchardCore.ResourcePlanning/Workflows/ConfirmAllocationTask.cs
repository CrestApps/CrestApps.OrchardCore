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
/// Confirms a tentative allocation: its hours become hard, with the over-capacity rule.
/// </summary>
public sealed class ConfirmAllocationTask : ResourcePlanningTaskActivity<ConfirmAllocationTask>
{
    private readonly IAllocationService _allocations;

    /// <summary>
    /// Initializes a new instance of the <see cref="ConfirmAllocationTask"/> class.
    /// </summary>
    public ConfirmAllocationTask(IAllocationService allocations, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<ConfirmAllocationTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _allocations = allocations;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Confirm Allocation"];

    /// <summary>Gets or sets the allocation, by id (Liquid).</summary>
    public string Allocation { get => GetProperty<string>(); set => SetProperty(value); }

    /// <summary>Gets or sets why the hours may go over capacity (Liquid).</summary>
    public string Reason { get => GetProperty<string>(); set => SetProperty(value); }

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        if (await _allocations.FindAsync(await EvaluateAsync(Allocation, workflowContext)) is not { } allocation)
        {
            return Outcome("NotFound");
        }

        var request = AllocationTaskValues.RequestOf(allocation);

        request.Kind = AllocationKind.Hard;
        request.OverrideReason = await EvaluateAsync(Reason, workflowContext) ?? allocation.OverrideReason;

        var result = await _allocations.ChangeAsync(allocation.ItemId, request, actor: null);

        workflowContext.LastResult = allocation.ItemId;

        return Outcome(result.Succeeded ? "Done" : "Refused");
    }
}
