using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using Json.Schema;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.ResourcePlanning.Workflows;

/// <summary>
/// Books hours of a person or a work role for a piece of work, as the site: confirmed hours over capacity need a reason.
/// </summary>
public sealed class BookAllocationTask : ResourcePlanningTaskActivity<BookAllocationTask>
{
    private readonly IAllocationService _allocations;

    /// <summary>
    /// Initializes a new instance of the <see cref="BookAllocationTask"/> class.
    /// </summary>
    public BookAllocationTask(IAllocationService allocations, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<BookAllocationTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _allocations = allocations;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Book Allocation"];

    /// <summary>Gets or sets the staff member, by id (Liquid).</summary>
    public string StaffMember { get => GetProperty<string>(); set => SetProperty(value); }

    /// <summary>Gets or sets the work role, by id (Liquid).</summary>
    public string WorkRole { get => GetProperty<string>(); set => SetProperty(value); }

    /// <summary>Gets or sets the work, as Kind:Id (Liquid).</summary>
    public string WorkItem { get => GetProperty<string>(); set => SetProperty(value); }

    /// <summary>Gets or sets the first day, yyyy-MM-dd (Liquid).</summary>
    public string StartDate { get => GetProperty<string>(); set => SetProperty(value); }

    /// <summary>Gets or sets the last day, yyyy-MM-dd (Liquid).</summary>
    public string EndDate { get => GetProperty<string>(); set => SetProperty(value); }

    /// <summary>Gets or sets the hours (Liquid).</summary>
    public string Hours { get => GetProperty<string>(); set => SetProperty(value); }

    /// <summary>Gets or sets whether the hours are each day's or the total's: Day or Total (Liquid).</summary>
    public string Per { get => GetProperty<string>(); set => SetProperty(value); }

    /// <summary>Gets or sets the kind: Soft or Hard (Liquid).</summary>
    public string Kind { get => GetProperty<string>(); set => SetProperty(value); }

    /// <summary>Gets or sets why confirmed hours may go over capacity (Liquid).</summary>
    public string Reason { get => GetProperty<string>(); set => SetProperty(value); }

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var start = AllocationTaskValues.Date(await EvaluateAsync(StartDate, workflowContext));
        var end = AllocationTaskValues.Date(await EvaluateAsync(EndDate, workflowContext)) ?? start;
        var hours = AllocationTaskValues.Minutes(await EvaluateAsync(Hours, workflowContext));

        if (start is null || hours is null)
        {
            return Outcome("NotFound");
        }

        var total = string.Equals(await EvaluateAsync(Per, workflowContext), "Total", StringComparison.OrdinalIgnoreCase);
        var result = await _allocations.BookAsync(new AllocationRequest
        {
            StaffMemberId = await EvaluateAsync(StaffMember, workflowContext),
            WorkRoleId = await EvaluateAsync(WorkRole, workflowContext),
            WorkItem = RecordRef.TryParse(await EvaluateAsync(WorkItem, workflowContext), out var item) ? item : default,
            StartDate = start.Value,
            EndDate = end.Value,
            MinutesPerDay = total ? null : hours,
            TotalMinutes = total ? hours : null,
            Kind = Enum.TryParse<AllocationKind>(await EvaluateAsync(Kind, workflowContext), ignoreCase: true, out var kind) ? kind : AllocationKind.Soft,
            OverrideReason = await EvaluateAsync(Reason, workflowContext),
        }, actor: null);

        workflowContext.LastResult = result.Allocation?.ItemId;

        return Outcome(result.Succeeded ? "Done" : "Refused");
    }
}
