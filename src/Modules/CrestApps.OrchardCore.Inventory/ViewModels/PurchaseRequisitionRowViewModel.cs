using CrestApps.OrchardCore.Inventory.Core.Models;

namespace CrestApps.OrchardCore.Inventory.ViewModels;

/// <summary>
/// A requisition as a row of the list.
/// </summary>
public class PurchaseRequisitionRowViewModel
{
    public PurchaseRequisition Requisition { get; set; }

    public bool CanEdit { get; set; }
}
