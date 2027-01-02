using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Inventory.Procurement;

/// <summary>
/// Delivers what a requisition holds for its demand, for items that aren't serialized (serialized ones need their
/// serial numbers, given on the requisition's page).
/// </summary>
public sealed class DeliverPurchaseRequisitionTask : ProcurementTaskActivity<DeliverPurchaseRequisitionTask>
{
    private readonly IServiceProvider _serviceProvider;

    public DeliverPurchaseRequisitionTask(IServiceProvider serviceProvider, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<DeliverPurchaseRequisitionTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _serviceProvider = serviceProvider;
    }

    public override LocalizedString DisplayText => S["Deliver Purchase Requisition"];

    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["Refused"])];

    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var ids = await RequisitionIdsAsync(workflowContext);
        var id = ids.Count > 0 ? ids[0] : null;

        if (_serviceProvider.GetService<IPurchaseRequisitionDelivery>() is not { } delivery || string.IsNullOrEmpty(id))
        {
            return Outcome("Refused");
        }

        var result = await delivery.DeliverAsync(id, new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal), new StockActor(null, S["Workflow"].Value));

        workflowContext.LastResult = result.Errors.Count == 0 ? result.Delivered : string.Join(" ", result.Errors);

        return Outcome(result.Errors.Count == 0 && result.Delivered > 0 ? "Done" : "Refused");
    }
}
