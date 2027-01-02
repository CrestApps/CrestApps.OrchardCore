using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.WorkOrders.Models;
using CrestApps.OrchardCore.WorkOrders.Services;

namespace CrestApps.OrchardCore.WorkOrders.Core.Services;

/// <summary>
/// What a work order bills, in which currency and to whom. Pure.
/// </summary>
public static class WorkOrderBillingRules
{
    /// <summary>
    /// Gives what a work order bills: its fixed price, or its billable lines at the quantities used (the estimate for
    /// services, labor and expenses with nothing recorded yet). Pure.
    /// </summary>
    /// <param name="workOrder">The work order.</param>
    /// <param name="type">Its type.</param>
    /// <returns>The amount.</returns>
    public static decimal BillableAmount(WorkOrder workOrder, WorkOrderType type)
    {
        ArgumentNullException.ThrowIfNull(workOrder);
        ArgumentNullException.ThrowIfNull(type);

        if (workOrder.AgreedPrice is { } agreed)
        {
            return agreed;
        }

        return type.BillingMode switch
        {
            WorkOrderBillingMode.FixedPrice => type.FixedPrice ?? 0,
            WorkOrderBillingMode.TimeAndMaterials => workOrder.Lines.Where(line => line.Billable).Sum(line => line.UnitPrice * (line.QuantityUsed > 0 || line.Kind == WorkOrderLineKind.Product ? line.QuantityUsed : line.QuantityEstimated)),
            _ => 0,
        };
    }

    /// <summary>
    /// What a completed work order bills: its billable lines when billed by time and materials, else one line at the
    /// agreed or fixed price; owed by its account, else its customer user, else its contact.
    /// </summary>
    /// <param name="workOrder">The work order.</param>
    /// <param name="type">Its type.</param>
    /// <param name="amount">The amount billed.</param>
    /// <returns>The billing request.</returns>
    public static WorkOrderBillingRequest CreateBillingRequest(WorkOrder workOrder, WorkOrderType type, decimal amount)
    {
        ArgumentNullException.ThrowIfNull(workOrder);
        ArgumentNullException.ThrowIfNull(type);

        var request = new WorkOrderBillingRequest
        {
            WorkOrder = workOrder,
            Amount = amount,
            Currency = CurrencyOf(workOrder, type),
            Payer = GetPayer(workOrder),
        };

        if (workOrder.AgreedPrice is null && type.BillingMode == WorkOrderBillingMode.TimeAndMaterials)
        {
            foreach (var line in workOrder.Lines.Where(line => line.Billable))
            {
                var quantity = line.QuantityUsed > 0 || line.Kind == WorkOrderLineKind.Product ? line.QuantityUsed : line.QuantityEstimated;

                if (quantity <= 0m)
                {
                    continue;
                }

                request.Lines.Add(new WorkOrderBillingLine
                {
                    Kind = line.Kind,
                    Description = line.Description,
                    Quantity = quantity,
                    UnitPrice = line.UnitPrice,
                    ProductId = line.ProductId,
                });
            }
        }
        else
        {
            request.Lines.Add(new WorkOrderBillingLine
            {
                Kind = WorkOrderLineKind.Service,
                Description = string.IsNullOrWhiteSpace(workOrder.Summary) ? workOrder.Number : workOrder.Summary,
                Quantity = 1m,
                UnitPrice = amount,
            });
        }

        return request;
    }

    /// <summary>
    /// Gets the currency a work order is billed in: the one its price was agreed in, else its type's. Pure.
    /// </summary>
    /// <param name="workOrder">The work order.</param>
    /// <param name="type">Its type; <see langword="null"/> when it has none.</param>
    /// <returns>The ISO code.</returns>
    public static string CurrencyOf(WorkOrder workOrder, WorkOrderType type)
    {
        ArgumentNullException.ThrowIfNull(workOrder);

        return workOrder.AgreedPrice is not null && !string.IsNullOrWhiteSpace(workOrder.AgreedCurrency)
            ? workOrder.AgreedCurrency
            : type?.Currency ?? "USD";
    }

    // Who owes the work order: its account, else its customer user, else its CRM contact.
    private static PartyRef GetPayer(WorkOrder workOrder)
    {
        if (!string.IsNullOrEmpty(workOrder.AccountId))
        {
            return new PartyRef(PartyKinds.Account, workOrder.AccountId);
        }

        if (!string.IsNullOrEmpty(workOrder.CustomerId))
        {
            return new PartyRef(PartyKinds.User, workOrder.CustomerId);
        }

        return string.IsNullOrEmpty(workOrder.ContactId)
            ? default
            : new PartyRef(PartyKinds.Contact, workOrder.ContactId);
    }
}
