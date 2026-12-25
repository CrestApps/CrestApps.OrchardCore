using CrestApps.OrchardCore.Inventory.Core.Models;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Hears about purchase orders the purchase order store adds, saves and removes, in the unit of work that changes
/// them: the Audit Trail of Inventory listens (PSA lane hardening-2, gap G6). Register one as a scoped
/// <see cref="IPurchaseOrderObserver"/>.
/// </summary>
public interface IPurchaseOrderObserver
{
    /// <summary>
    /// A purchase order was added.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task CreatedAsync(PurchaseOrder order, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// A purchase order was saved: changed, approved, sent, received or canceled.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="previous">The status it had when the store read it, or <see langword="null"/> when it was read
    /// another way.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task UpdatedAsync(PurchaseOrder order, PurchaseOrderStatus? previous, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// A purchase order was removed.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task DeletedAsync(PurchaseOrder order, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
