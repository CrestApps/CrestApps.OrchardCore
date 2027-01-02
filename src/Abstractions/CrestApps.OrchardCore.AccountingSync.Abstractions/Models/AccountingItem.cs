namespace CrestApps.OrchardCore.AccountingSync.Models;

/// <summary>
/// An item (a product or service) to find or create at the accounting package.
/// </summary>
public sealed class AccountingItem
{
    /// <summary>
    /// Gets or sets the site's product id, or <c>kind:{line kind}</c>.
    /// </summary>
    public string LocalId { get; set; }

    /// <summary>
    /// Gets or sets the name the item is found or created by.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the item's code, when it has one.
    /// </summary>
    public string Sku { get; set; }
}
