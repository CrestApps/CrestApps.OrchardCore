using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Projects.Workflows;

/// <summary>
/// Submits a draft change order for approval.
/// </summary>
public sealed class SubmitChangeOrderTask : ProjectsTaskActivity<SubmitChangeOrderTask>
{
    private readonly ChangeOrderStore _changeOrders;
    private readonly IChangeOrderService _service;

    /// <summary>
    /// Initializes a new instance of the <see cref="SubmitChangeOrderTask"/> class.
    /// </summary>
    public SubmitChangeOrderTask(ChangeOrderStore changeOrders, IChangeOrderService service, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<SubmitChangeOrderTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _changeOrders = changeOrders;
        _service = service;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Submit Change Order"];

    /// <summary>Gets or sets the change order, by id (Liquid).</summary>
    public string ChangeOrder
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

        var result = await _service.SubmitAsync(changeOrder.ItemId, null);

        workflowContext.LastResult = changeOrder.ItemId;

        return Outcome(result.Succeeded ? "Done" : "Refused");
    }
}
