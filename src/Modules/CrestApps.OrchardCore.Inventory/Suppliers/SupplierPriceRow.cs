using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Inventory.Suppliers;

/// <summary>
/// One price of a supplier's price list in its editor.
/// </summary>
public class SupplierPriceRow
{
    /// <summary>
    /// Gets or sets the stock item picked: the product or variant priced.
    /// </summary>
    public string StockItemId { get; set; }

    /// <summary>
    /// Gets or sets the product of a saved price, kept when no stock item shows it.
    /// </summary>
    public string ProductId { get; set; }

    /// <summary>
    /// Gets or sets the variant of a saved price, kept when no stock item shows it.
    /// </summary>
    public string VariantId { get; set; }

    /// <summary>
    /// Gets or sets the title of a saved price, shown when no stock item shows it.
    /// </summary>
    public string Title { get; set; }

    public int? MinQuantity { get; set; }

    public decimal? UnitCost { get; set; }

    public DateTime? ValidFrom { get; set; }

    public DateTime? ValidTo { get; set; }

    public int? LeadTimeDays { get; set; }

    /// <summary>
    /// Gets whether nothing was entered in the row, which is dropped.
    /// </summary>
    [BindNever]
    public bool IsBlank
        => string.IsNullOrWhiteSpace(StockItemId) && string.IsNullOrWhiteSpace(ProductId) && UnitCost is null;
}
