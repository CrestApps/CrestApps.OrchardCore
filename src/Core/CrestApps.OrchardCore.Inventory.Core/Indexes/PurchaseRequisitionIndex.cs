using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;

namespace CrestApps.OrchardCore.Inventory.Core.Indexes;

/// <summary>
/// One row per purchase requisition, for its list, its scope filter and its data set.
/// </summary>
public sealed class PurchaseRequisitionIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the number.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets the title in upper case, for search.
    /// </summary>
    public string NormalizedTitle { get; set; }

    /// <summary>
    /// Gets or sets where it stands.
    /// </summary>
    public PurchaseRequisitionStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the demand, as <c>Kind:Id</c>.
    /// </summary>
    public string Demand { get; set; }

    /// <summary>
    /// Gets or sets the customer account.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets the user who asked for it.
    /// </summary>
    public string OwnerId { get; set; }

    /// <summary>
    /// Gets or sets when it was created.
    /// </summary>
    public DateTime CreatedUtc { get; set; }
}
