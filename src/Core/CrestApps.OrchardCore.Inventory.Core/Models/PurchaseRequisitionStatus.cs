namespace CrestApps.OrchardCore.Inventory.Core.Models;

/// <summary>
/// Where a purchase requisition stands.
/// </summary>
public enum PurchaseRequisitionStatus
{
    /// <summary>
    /// Being put together by the person asking.
    /// </summary>
    Draft = 0,

    /// <summary>
    /// Sent to purchasing; waiting to be ordered.
    /// </summary>
    Submitted = 1,

    /// <summary>
    /// Every unit is ordered from a supplier or held from stock.
    /// </summary>
    Ordered = 2,

    /// <summary>
    /// Every unit is in, ready to deliver.
    /// </summary>
    Received = 3,

    /// <summary>
    /// Every unit was delivered for the demand.
    /// </summary>
    Delivered = 4,

    /// <summary>
    /// Stopped; what was held for it was let go.
    /// </summary>
    Canceled = 5,
}
