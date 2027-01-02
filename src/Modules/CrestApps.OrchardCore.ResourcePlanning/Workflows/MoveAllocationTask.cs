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
/// Moves an allocation to other dates, keeping its hours and kind.
/// </summary>
public sealed class MoveAllocationTask : ResourcePlanningTaskActivity<MoveAllocationTask>
{
    private readonly IAllocationService _allocations;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoveAllocationTask"/> class.
    /// </summary>
    public MoveAllocationTask(IAllocationService allocations, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<MoveAllocationTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _allocations = allocations;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Move Allocation"];

    /// <summary>Gets or sets the allocation, by id (Liquid).</summary>
    public string Allocation { get => GetProperty<string>(); set => SetProperty(value); }

    /// <summary>Gets or sets the new first day, yyyy-MM-dd (Liquid).</summary>
    public string StartDate { get => GetProperty<string>(); set => SetProperty(value); }

    /// <summary>Gets or sets the new last day, yyyy-MM-dd (Liquid).</summary>
    public string EndDate { get => GetProperty<string>(); set => SetProperty(value); }

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var start = AllocationTaskValues.Date(await EvaluateAsync(StartDate, workflowContext));

        if (await _allocations.FindAsync(await EvaluateAsync(Allocation, workflowContext)) is not { } allocation || start is null)
        {
            return Outcome("NotFound");
        }

        var end = AllocationTaskValues.Date(await EvaluateAsync(EndDate, workflowContext)) ?? start.Value.AddDays(allocation.EndDate.DayNumber - allocation.StartDate.DayNumber);
        var request = AllocationTaskValues.RequestOf(allocation);

        request.StartDate = start.Value;
        request.EndDate = end;

        var result = await _allocations.ChangeAsync(allocation.ItemId, request, actor: null);

        workflowContext.LastResult = allocation.ItemId;

        return Outcome(result.Succeeded ? "Done" : "Refused");
    }
}
