using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory.AI;

/// <summary>
/// Marks a draft purchase order with at least one line as ordered, through <see cref="PurchaseOrderOrdering"/> as the
/// Mark ordered button of Commerce › Purchase orders does, so an approval policy can hold it for approval first. It
/// records the status only: nothing is sent to the supplier.
/// </summary>
internal sealed class MarkPurchaseOrderOrderedTool : PurchaseOrderAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "markPurchaseOrderOrdered";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "purchaseOrderId": {
          "type": "string",
          "description": "The draft purchase order, by id or number."
        }
      },
      "required": ["purchaseOrderId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Marks a draft purchase order with at least one line as ordered, so its items can be received when they arrive. When an approval policy covers its total, it waits for approval instead and is ordered once approved. It records the status only and sends nothing to the supplier.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var (order, error) = await FindOrderAsync(services, ReadString(arguments, "purchaseOrderId"), cancellationToken);

        if (order is null)
        {
            return error;
        }

        if (!order.IsDraft)
        {
            return $"Nothing was changed: purchase order {order.Number} was already ordered (it is {StatusName(order.Status)}).";
        }

        if (order.Lines.Count == 0)
        {
            return $"Nothing was changed: add the items to order to {order.Number} first (savePurchaseOrder).";
        }

        if (await WriteEarlierWorkAsync(services, cancellationToken) is { } earlierError)
        {
            return earlierError;
        }

        // The same ordering as the page's Mark Ordered button: a purchase order approval policy can hold it first.
        var outcome = await services.GetRequiredService<PurchaseOrderOrdering>().MarkOrderedAsync(order, caller, cancellationToken);

        if (outcome == PurchaseOrderOrderingOutcome.UnknownCurrency)
        {
            return $"Nothing was changed: purchase order {order.Number} is in '{order.Currency}', which is not one of the site's currencies. Change its currency with savePurchaseOrder first.";
        }

        if (await CommitAsync(services, null, cancellationToken) is { } commitError)
        {
            return commitError;
        }

        var locations = await services.GetRequiredService<IInventoryLocationService>().GetLocationsAsync();

        return Json(new
        {
            purchaseOrder = await SummarizeAsync(services, order, locations),
            message = outcome == PurchaseOrderOrderingOutcome.PendingApproval
                ? $"Purchase order {order.Number} needs approval before it's ordered: it waits in Approvals and is ordered once approved. Nothing was sent to the supplier."
                : $"Purchase order {order.Number} is marked ordered. Receive its items with receivePurchaseOrder when they arrive. Nothing was sent to the supplier.",
        });
    }
}
