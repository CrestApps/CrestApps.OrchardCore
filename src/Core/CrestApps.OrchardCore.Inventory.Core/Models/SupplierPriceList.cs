using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Inventory.Core.Models;

/// <summary>
/// What a supplier charges the business for the products it sells it (plan M16 (6)): prices per product or variant, in
/// the supplier's currency, with quantity breaks, the days they are valid and, optionally, their own lead time. One per
/// supplier account. A purchase order or requisition line takes its unit cost from it when it is added, and a
/// purchase order made from requisitions takes its costs from it; the buyer can still change them.
/// </summary>
public sealed class SupplierPriceList : CatalogItem
{
    /// <summary>
    /// Gets or sets the content item id of the supplier's account (an account with a supplier part).
    /// </summary>
    public string SupplierAccountId { get; set; }

    /// <summary>
    /// Gets or sets the ISO-4217 currency the prices are in: the supplier's currency. A price applies only to purchase
    /// orders and requisitions in this currency.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets the prices.
    /// </summary>
    public List<SupplierPrice> Prices { get; set; } = [];

    /// <summary>
    /// Gets or sets when the list was first saved.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the list last changed.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }
}
