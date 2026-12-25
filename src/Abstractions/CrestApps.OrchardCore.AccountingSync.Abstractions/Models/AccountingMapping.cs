using CrestApps.Core.Models;
using CrestApps.OrchardCore.Models;

namespace CrestApps.OrchardCore.AccountingSync.Models;

/// <summary>
/// Links one of the site's customers, items or tax codes to its record in the accounting package, so an exported
/// invoice names the package's own customer, item and tax code. The sync adds the customer and item mappings it creates
/// at the package itself; an administrator adds the others, such as the item that time is posted to.
/// </summary>
public sealed class AccountingMapping : CatalogItem, IAuditedModel
{
    /// <summary>
    /// Gets or sets the kind of the site's record (<see cref="AccountingSyncConstants.MappingKinds"/>).
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the accounting provider the mapping is for, such as <c>QuickBooksOnline</c>.
    /// </summary>
    public string ProviderName { get; set; }

    /// <summary>
    /// Gets or sets the site's record: a party (<c>Account:{id}</c>) for a customer, a product id or <c>kind:{line kind}</c>
    /// for an item, a tax category code for a tax code.
    /// </summary>
    public string LocalId { get; set; }

    /// <summary>
    /// Gets or sets the name of the site's record, as it was when the mapping was made.
    /// </summary>
    public string LocalName { get; set; }

    /// <summary>
    /// Gets or sets the id of the record in the accounting package.
    /// </summary>
    public string ExternalId { get; set; }

    /// <summary>
    /// Gets or sets the name of the record in the accounting package.
    /// </summary>
    public string ExternalName { get; set; }

    /// <inheritdoc/>
    public DateTime CreatedUtc { get; set; }

    /// <inheritdoc/>
    public DateTime? ModifiedUtc { get; set; }

    /// <inheritdoc/>
    public string OwnerId { get; set; }

    /// <inheritdoc/>
    public string Author { get; set; }
}
