using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>
/// Starts the billing review events after billing review's work is saved.
/// </summary>
internal sealed class BillingReviewWorkflowObserver : IBillingReviewObserver
{
    public Task OnReviewedAsync(string action, IReadOnlyList<BillableItem> items, CancellationToken cancellationToken = default)
    {
        var ids = items.Select(item => item.ItemId).ToList();

        Trigger(nameof(BillableItemsReviewedEvent), new Dictionary<string, object>
        {
            ["Action"] = action,
            ["ItemIds"] = ids,
            ["Count"] = ids.Count,
        }, ids.FirstOrDefault());

        return Task.CompletedTask;
    }

    public Task OnPostedAsync(BillingPostResult result, CancellationToken cancellationToken = default)
    {
        var invoices = result.Invoices.Select(invoice => invoice.InvoiceId).ToList();

        Trigger(nameof(BillingPostedEvent), new Dictionary<string, object>
        {
            ["InvoiceIds"] = invoices,
            ["ItemIds"] = result.PostedItemIds.ToList(),
            ["Count"] = result.PostedItemIds.Count,
        }, invoices.FirstOrDefault());

        return Task.CompletedTask;
    }

    internal static void Trigger(string eventName, IDictionary<string, object> input, string correlationId)
        => ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(eventName, input, correlationId));
}
