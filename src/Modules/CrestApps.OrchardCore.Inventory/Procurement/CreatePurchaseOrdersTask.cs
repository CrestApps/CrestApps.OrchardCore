using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Inventory.Procurement;

/// <summary>
/// Turns submitted requisitions into draft purchase orders, one per supplier; with no ids, every submitted one.
/// </summary>
public sealed class CreatePurchaseOrdersTask : ProcurementTaskActivity<CreatePurchaseOrdersTask>
{
    private readonly IPurchaseRequisitionService _requisitions;
    private readonly PurchaseRequisitionStore _store;

    public CreatePurchaseOrdersTask(IPurchaseRequisitionService requisitions, PurchaseRequisitionStore store, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<CreatePurchaseOrdersTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _requisitions = requisitions;
        _store = store;
    }

    public override LocalizedString DisplayText => S["Create Purchase Orders From Requisitions"];

    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["Nothing"])];

    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var ids = await RequisitionIdsAsync(workflowContext);

        if (ids.Count == 0)
        {
            ids = [.. (await _store.ListByStatusAsync(PurchaseRequisitionStatus.Submitted, 500)).Select(requisition => requisition.ItemId)];
        }

        var result = await _requisitions.CreatePurchaseOrdersAsync(ids, new StockActor(null, S["Workflow"].Value));

        workflowContext.LastResult = result.PurchaseOrders.Select(order => order.ItemId).ToArray();

        return Outcome(result.PurchaseOrders.Count > 0 ? "Done" : "Nothing");
    }
}
