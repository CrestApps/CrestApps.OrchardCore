namespace CrestApps.OrchardCore.Inventory.ViewModels;

/// <summary>
/// A line of a requisition as the editor posts it.
/// </summary>
public class PurchaseRequisitionLineViewModel
{
    public string LineId { get; set; }

    public int? Quantity { get; set; }

    public decimal? UnitCost { get; set; }

    public string SupplierAccountId { get; set; }

    public string Supplier { get; set; }

    public bool Remove { get; set; }

    /// <summary>
    /// Gets or sets the serial numbers of the units to deliver, one per line of text, for a serialized item.
    /// </summary>
    public string SerialNumbers { get; set; }
}
