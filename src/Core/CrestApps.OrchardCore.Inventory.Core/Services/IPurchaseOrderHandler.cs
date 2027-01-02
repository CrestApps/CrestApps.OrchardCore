using CrestApps.OrchardCore.Inventory.Core.Models;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Takes part in a purchase order being marked ordered: it may hold the order for an approval first, such as the
/// <c>PurchaseOrder</c> approval type does for a total that needs one. It also hears when an order is canceled or a
/// draft deleted. Register one with
/// <see cref="PurchaseOrderHandlerServiceCollectionExtensions.AddPurchaseOrderHandler{THandler}"/>.
/// </summary>
public interface IPurchaseOrderHandler
{
    /// <summary>
    /// Runs before a draft is marked ordered, in the unit of work that saves it.
    /// </summary>
    /// <param name="context">The order and who orders it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OrderingAsync(PurchaseOrderOrderingContext context, CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs after a purchase order is canceled, or a draft deleted, in the unit of work that saves it: what it was for,
    /// such as requisition lines or a pending approval, is released.
    /// </summary>
    /// <param name="order">The purchase order, canceled or deleted.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task ClosedAsync(PurchaseOrder order, CancellationToken cancellationToken = default);
}
