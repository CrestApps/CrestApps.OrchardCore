using YesSql.Indexes;

namespace CrestApps.OrchardCore.Inventory.Core.Indexes;

/// <summary>
/// One row per published account that is a supplier, to list and find suppliers by name or code.
/// </summary>
public sealed class SupplierIndex : MapIndex
{
    /// <summary>
    /// Gets or sets the account's content item id.
    /// </summary>
    public string AccountContentItemId { get; set; }

    /// <summary>
    /// Gets or sets the account's name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the business's code for the supplier.
    /// </summary>
    public string SupplierCode { get; set; }
}
