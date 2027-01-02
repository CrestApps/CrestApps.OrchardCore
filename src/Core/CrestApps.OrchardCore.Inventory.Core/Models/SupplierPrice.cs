namespace CrestApps.OrchardCore.Inventory.Core.Models;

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
