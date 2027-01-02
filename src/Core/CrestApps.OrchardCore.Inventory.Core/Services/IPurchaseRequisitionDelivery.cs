namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Delivers what a requisition holds for its demand: the units taken from stock or received for it leave stock, issued
/// to the demand, with the serial numbers of serialized items.
/// </summary>
public interface IPurchaseRequisitionDelivery
{
    /// <summary>
    /// Delivers the units of a requisition that are ready, under a lock on it. A serialized line needs one serial number
    /// per unit delivered; a serial number already issued is refused.
    /// </summary>
    /// <param name="requisitionId">The requisition.</param>
    /// <param name="serialNumbers">The serial numbers to deliver, by requisition line id.</param>
    /// <param name="actor">Who delivers them.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many units were delivered, and why lines were refused.</returns>
    Task<PurchaseRequisitionDeliveryResult> DeliverAsync(string requisitionId, IReadOnlyDictionary<string, IReadOnlyList<string>> serialNumbers, StockActor actor, CancellationToken cancellationToken = default);
}
