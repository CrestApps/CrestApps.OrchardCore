using CrestApps.OrchardCore.Inventory.Core.Models;

namespace CrestApps.OrchardCore.Inventory.Services;

/// <summary>
/// What a purchase order commits to pay: the supplier, the currency, and each line's quantity and cost.
/// </summary>
public sealed record PurchaseOrderTerms(string Supplier, string SupplierAccountId, string Currency, string Lines)
{
    /// <summary>
    /// Reads a purchase order's terms.
    /// </summary>
    /// <param name="order">The purchase order.</param>
    /// <returns>The terms.</returns>
    public static PurchaseOrderTerms Of(PurchaseOrder order)
    {
        ArgumentNullException.ThrowIfNull(order);

        return new PurchaseOrderTerms(
            order.Supplier,
            order.SupplierAccountId,
            order.Currency,
            string.Join('|', order.Lines.Select(line => string.Join(':', line.LineId, line.StockItemId, line.Ordered.ToString(System.Globalization.CultureInfo.InvariantCulture), Normalize(line.UnitCost).ToString(System.Globalization.CultureInfo.InvariantCulture)))));
    }

    // 1.5 and 1.50 are the same cost: the trailing zeros a form posts don't make a change.
    private static decimal Normalize(decimal value)
        => value / 1.000000000000000000000000000000000m;
}
