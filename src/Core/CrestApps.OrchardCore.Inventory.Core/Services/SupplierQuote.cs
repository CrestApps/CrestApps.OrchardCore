using CrestApps.OrchardCore.Inventory.Core.Models;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// What a supplier charges for a product or variant.
/// </summary>
/// <param name="Supplier">The supplier.</param>
/// <param name="Price">The price that applies, or <see langword="null"/> when none does.</param>
/// <param name="Currency">The currency of the price list, or <see langword="null"/> when the supplier has none.</param>
public sealed record SupplierQuote(SupplierInfo Supplier, SupplierPrice Price, string Currency)
{
    /// <summary>
    /// Gets the cost of one unit, or <see langword="null"/> when no price applies.
    /// </summary>
    public decimal? UnitCost
        => Price?.UnitCost;

    /// <summary>
    /// Gets how many days the supplier takes to deliver: the price's lead time when it has one, else the supplier's.
    /// </summary>
    public int? LeadTimeDays
        => Price?.LeadTimeDays ?? Supplier?.LeadTimeDays;
}
