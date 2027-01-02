using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Inventory.AI;

/// <summary>
/// Says which purchase order a call cancels, before a person approves it.
/// </summary>
internal sealed class PurchaseOrderCallDescriber : IAIToolCallDescriber
{
    private readonly IPurchaseOrderStore _orders;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PurchaseOrderCallDescriber"/> class.
    /// </summary>
    /// <param name="orders">The purchase orders.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public PurchaseOrderCallDescriber(
        IPurchaseOrderStore orders,
        IStringLocalizer<PurchaseOrderCallDescriber> stringLocalizer)
    {
        _orders = orders;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async ValueTask<string> DescribeAsync(string toolName, AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var id = InventoryAIToolBase.ReadString(arguments, "purchaseOrderId");
        var order = id is null ? null : await _orders.FindByIdAsync(id, cancellationToken);

        if (order is null)
        {
            return S["This will be refused: no purchase order has the id '{0}'.", id];
        }

        if (!PurchaseOrderRules.CanChange(order))
        {
            return S["This will be refused: purchase order {0} was received or canceled already.", order.Number];
        }

        var total = AIToolCallText.Money(order.Lines.Sum(line => line.Ordered * line.UnitCost), order.Currency);

        return string.IsNullOrWhiteSpace(order.Supplier)
            ? S["Cancel purchase order {0} of {1}. What hasn't arrived is no longer expected. The supplier is not told.", order.Number, total]
            : S["Cancel purchase order {0} to {1} of {2}. What hasn't arrived is no longer expected. The supplier is not told.", order.Number, order.Supplier, total];
    }
}
