using System.Text.Json;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Inventory.Suppliers;

/// <summary>
/// A supplier's prices, as its editor edits them.
/// </summary>
public class SupplierPriceListEditViewModel
{
    public List<SupplierPriceRow> Prices { get; set; } = [];

    [BindNever]
    public string Currency { get; set; }

    [BindNever]
    public string SearchEndpoint { get; set; }

    [BindNever]
    public Dictionary<string, string> ItemNames { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the picker's first choice for a row, as the item selector reads it.
    /// </summary>
    public string InitialItemsJson(SupplierPriceRow row)
        => string.IsNullOrEmpty(row?.StockItemId)
            ? "[]"
            : JsonSerializer.Serialize(new[] { new { value = row.StockItemId, text = ItemNames.TryGetValue(row.StockItemId, out var name) ? name : row.StockItemId } });
}
