using System.Globalization;
using CrestApps.OrchardCore.Inventory.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Inventory.Procurement;

/// <summary>
/// Starts the requisition events after the unit of work commits.
/// </summary>
internal static class RequisitionWorkflowEvents
{
    public static Task TriggerAsync(string name, PurchaseRequisition requisition, PurchaseRequisitionStatus? previous)
    {
        var input = new Dictionary<string, object>
        {
            ["RequisitionId"] = requisition.ItemId,
            ["Number"] = requisition.Number,
            ["Title"] = requisition.Title,
            ["Status"] = requisition.Status.ToString(),
            ["PreviousStatus"] = previous?.ToString(),
            ["Demand"] = requisition.Demand.IsEmpty ? null : requisition.Demand.ToString(),
            ["AccountId"] = requisition.AccountId,
            ["Currency"] = requisition.Currency,
            ["Total"] = requisition.Total.ToString(CultureInfo.InvariantCulture),
            ["PurchaseOrderIds"] = requisition.Lines.Select(line => line.PurchaseOrderId).Where(id => id is not null).Distinct(StringComparer.Ordinal).ToArray(),
        };

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(name, input, requisition.ItemId));

        return Task.CompletedTask;
    }
}
