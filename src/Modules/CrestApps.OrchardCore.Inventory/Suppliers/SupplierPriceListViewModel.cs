using CrestApps.OrchardCore.Inventory.Core.Models;

namespace CrestApps.OrchardCore.Inventory.Suppliers;

/// <summary>
/// A supplier's prices, as the account's page shows them.
/// </summary>
public class SupplierPriceListViewModel
{
    public string Currency { get; set; }

    public IReadOnlyList<SupplierPrice> Prices { get; set; } = [];
}
