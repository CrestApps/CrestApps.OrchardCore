using CrestApps.OrchardCore.Inventory.Core.Models;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Hears about purchase requisitions changing status, after the change is made in the unit of work.
/// </summary>
public interface IPurchaseRequisitionObserver
{
    /// <summary>
    /// A requisition moved from one status to another.
    /// </summary>
    /// <param name="requisition">The requisition.</param>
    /// <param name="previous">The status it had.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task StatusChangedAsync(PurchaseRequisition requisition, PurchaseRequisitionStatus previous, CancellationToken cancellationToken = default);
}
