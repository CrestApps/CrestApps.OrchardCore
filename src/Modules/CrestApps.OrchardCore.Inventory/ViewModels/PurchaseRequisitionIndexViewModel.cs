using OrchardCore.Admin;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Inventory.ViewModels;

/// <summary>
/// Commerce › Requisitions.
/// </summary>
public class PurchaseRequisitionIndexViewModel
{
    public PurchaseRequisitionIndexOptions Options { get; set; }

    public AdminListContext List { get; set; }

    /// <summary>
    /// Gets or sets whether the user may start a requisition.
    /// </summary>
    public bool CanRequest { get; set; }

    /// <summary>
    /// Gets or sets whether the user manages every requisition, and so may order them.
    /// </summary>
    public bool CanManage { get; set; }

    /// <summary>
    /// Gets or sets how many requisitions wait to be ordered.
    /// </summary>
    public int SubmittedCount { get; set; }
}
