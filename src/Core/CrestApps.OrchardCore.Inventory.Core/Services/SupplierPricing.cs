using CrestApps.OrchardCore.Inventory.Core.Models;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Finds the price a supplier price list gives a product or variant, for a quantity, a currency and a day.
/// </summary>
public static class SupplierPricing
{
    /// <summary>
    /// Returns the valid price of a supplier price list for a quantity, or <see langword="null"/> when none applies.
    /// </summary>
    /// <remarks>
    /// A price applies when it is for the product (and the variant, or every variant), the list is in the currency
    /// asked for, its starting quantity is not above the quantity and the day is between its first and last day. Of
    /// those, a variant's own price wins over the product's, then the highest starting quantity (the quantity break),
    /// then the price that started last, then the lowest cost. A list in another currency gives no price: costs are
    /// never converted.
    /// </remarks>
    /// <param name="list">The price list.</param>
    /// <param name="productId">The product's content item id.</param>
    /// <param name="variantId">The variant, or <see langword="null"/>.</param>
    /// <param name="quantity">How many units are bought; less than one counts as one.</param>
    /// <param name="currency">The currency of the purchase order or requisition, or <see langword="null"/> to take the
    /// list's.</param>
    /// <param name="day">The day the price must be valid on.</param>
    /// <returns>The price, or <see langword="null"/>.</returns>
    public static SupplierPrice Find(SupplierPriceList list, string productId, string variantId, int quantity, string currency, DateOnly day)
    {
        if (list?.Prices is not { Count: > 0 } || string.IsNullOrEmpty(productId))
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(currency) && !string.Equals(list.Currency, currency.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var units = Math.Max(1, quantity);
        var variant = string.IsNullOrEmpty(variantId) ? null : variantId;

        return list.Prices
            .Where(price => price is not null &&
                string.Equals(price.ProductId, productId, StringComparison.Ordinal) &&
                (string.IsNullOrEmpty(price.VariantId) || string.Equals(price.VariantId, variant, StringComparison.Ordinal)) &&
                Math.Max(1, price.MinQuantity) <= units &&
                price.IsValidOn(day))
            .OrderByDescending(price => !string.IsNullOrEmpty(price.VariantId))
            .ThenByDescending(price => Math.Max(1, price.MinQuantity))
            .ThenByDescending(price => price.ValidFrom ?? DateOnly.MinValue)
            .ThenBy(price => price.UnitCost)
            .FirstOrDefault();
    }

    /// <summary>
    /// Takes the quantity and cost of each line of a purchase order before it is changed, so the prices that change
    /// with a line's quantity follow it (<see cref="ISupplierPriceService.PriceOrderAsync"/>).
    /// </summary>
    /// <param name="order">The purchase order.</param>
    /// <returns>The quantity and cost of each line, by line id.</returns>
    public static IReadOnlyDictionary<string, (int Ordered, decimal UnitCost)> Snapshot(PurchaseOrder order)
        => (order?.Lines ?? [])
            .Where(line => !string.IsNullOrEmpty(line?.LineId))
            .GroupBy(line => line.LineId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => (group.First().Ordered, group.First().UnitCost), StringComparer.Ordinal);
}
