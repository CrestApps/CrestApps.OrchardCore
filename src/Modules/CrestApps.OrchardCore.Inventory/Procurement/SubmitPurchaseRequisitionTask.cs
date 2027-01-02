using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Inventory.Procurement;

/// <summary>
/// Sends a draft requisition to purchasing.
/// </summary>
public sealed class SubmitPurchaseRequisitionTask : ProcurementTaskActivity<SubmitPurchaseRequisitionTask>
{
    private readonly IPurchaseRequisitionService _requisitions;

    public SubmitPurchaseRequisitionTask(IPurchaseRequisitionService requisitions, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<SubmitPurchaseRequisitionTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _requisitions = requisitions;
    }

    public override LocalizedString DisplayText => S["Submit Purchase Requisition"];

    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["Refused"])];

    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var ids = await RequisitionIdsAsync(workflowContext);
        var id = ids.Count > 0 ? ids[0] : null;
        var result = await _requisitions.SubmitAsync(id);

        workflowContext.LastResult = result.Succeeded ? result.Requisition.ItemId : string.Join(" ", result.Errors);

        return Outcome(result.Succeeded ? "Done" : "Refused");
    }
}
