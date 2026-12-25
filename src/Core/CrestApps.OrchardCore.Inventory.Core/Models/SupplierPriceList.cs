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

/// <summary>
/// One price on a supplier's price list: the cost of one unit of a product or variant from a quantity on, between two
/// days.
/// </summary>
public sealed class SupplierPrice
{
    /// <summary>
    /// Gets or sets the content item id of the product.
    /// </summary>
    public string ProductId { get; set; }

    /// <summary>
    /// Gets or sets the variant the price is for, or <see langword="null"/> for every variant of the product (or a
    /// product without variants). A variant's own price wins over the product's.
    /// </summary>
    public string VariantId { get; set; }

    /// <summary>
    /// Gets or sets the SKU of the product or variant when the price was saved, to show and to import by. A recipe can
    /// name the product by its SKU alone.
    /// </summary>
    public string Sku { get; set; }

    /// <summary>
    /// Gets or sets the title of the product or variant when the price was saved, to show.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets the quantity the price starts at, one or more: the price with the highest starting quantity not
    /// above the quantity bought applies (a quantity break).
    /// </summary>
    public int MinQuantity { get; set; } = 1;

    /// <summary>
    /// Gets or sets the cost of one unit, in the list's currency.
    /// </summary>
    public decimal UnitCost { get; set; }

    /// <summary>
    /// Gets or sets the first day the price is valid, or <see langword="null"/> for no start. A pure date.
    /// </summary>
    public DateOnly? ValidFrom { get; set; }

    /// <summary>
    /// Gets or sets the last day the price is valid, or <see langword="null"/> for no end. A pure date.
    /// </summary>
    public DateOnly? ValidTo { get; set; }

    /// <summary>
    /// Gets or sets how many days the supplier takes to deliver at this price, or <see langword="null"/> for the
    /// supplier's usual lead time (<see cref="SupplierPart.LeadTimeDays"/>).
    /// </summary>
    public int? LeadTimeDays { get; set; }

    /// <summary>
    /// Returns whether the price is valid on a day.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns><see langword="true"/> when the day is between its first and last day, both included.</returns>
    public bool IsValidOn(DateOnly day)
        => (ValidFrom is not { } from || from <= day) && (ValidTo is not { } to || day <= to);
}
