using CrestApps.OrchardCore.Inventory.Core.Models;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// What a page of purchase requisitions is narrowed to.
/// </summary>
public sealed class PurchaseRequisitionQuery
{
    /// <summary>
    /// Gets or sets the start of a number or a title to find.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets the status to show, or <see langword="null"/> for the open ones (neither delivered nor canceled).
    /// </summary>
    public PurchaseRequisitionStatus? Status { get; set; }

    /// <summary>
    /// Gets or sets whether every status is shown.
    /// </summary>
    public bool All { get; set; }

    /// <summary>
    /// Gets or sets the demand to show the requisitions of, as <c>Kind:Id</c>, or <see langword="null"/>.
    /// </summary>
    public string Demand { get; set; }
}
