using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using Json.Schema;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Projects.Workflows;

/// <summary>
/// Approves or rejects a submitted change order.
/// </summary>
public sealed class DecideChangeOrderTask : ProjectsTaskActivity<DecideChangeOrderTask>
{
    private readonly ChangeOrderStore _changeOrders;
    private readonly IChangeOrderService _service;

    /// <summary>
    /// Initializes a new instance of the <see cref="DecideChangeOrderTask"/> class.
    /// </summary>
    public DecideChangeOrderTask(ChangeOrderStore changeOrders, IChangeOrderService service, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<DecideChangeOrderTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _changeOrders = changeOrders;
        _service = service;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Decide Change Order"];

    /// <summary>Gets or sets the change order, by id (Liquid).</summary>
    public string ChangeOrder
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets the decision: Approved or Rejected (Liquid).</summary>
    public string Status
    {
        get => GetProperty(() => "Approved");
        set => SetProperty(value);
    }

    /// <summary>Gets or sets the note kept with the decision (Liquid).</summary>
    public string Reason
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["Refused"]), new Outcome(S["NotFound"])];

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var key = await EvaluateAsync(ChangeOrder, workflowContext);

        if (string.IsNullOrEmpty(key) || await _changeOrders.FindByIdAsync(key) is not { } changeOrder)
        {
            return Outcome("NotFound");
        }

        var reject = string.Equals(await EvaluateAsync(Status, workflowContext), nameof(ChangeOrderStatus.Rejected), StringComparison.OrdinalIgnoreCase);
        var note = await EvaluateAsync(Reason, workflowContext);
        var result = reject
            ? await _service.RejectAsync(changeOrder.ItemId, null, "Workflow", note)
            : await _service.ApproveAsync(changeOrder.ItemId, null, "Workflow", note);

        workflowContext.LastResult = changeOrder.ItemId;

        return Outcome(result.Succeeded ? "Done" : "Refused");
    }
}
