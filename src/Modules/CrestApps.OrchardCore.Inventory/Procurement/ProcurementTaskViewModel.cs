namespace CrestApps.OrchardCore.Inventory.Procurement;

/// <summary>
/// The settings of a procurement task.
/// </summary>
public class ProcurementTaskViewModel
{
    /// <summary>
    /// Gets or sets the requisition's id, or ids separated by commas (Liquid).
    /// </summary>
    public string RequisitionId { get; set; }
}
