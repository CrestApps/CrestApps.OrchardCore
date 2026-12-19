using CrestApps.OrchardCore.Inventory.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// The commands of purchase requisitions. Each works in the caller's unit of work under a lock on the requisitions it
/// changes, re-reading them inside it; requisitions and purchase orders are concurrency-checked, so the caller commits
/// and turns a conflict into "try again". Callers check the user may change the requisitions first
/// (<see cref="IPurchaseRequisitionAccessService"/>).
/// </summary>
public interface IPurchaseRequisitionService
{
    /// <summary>
    /// Sends a draft with lines to purchasing.
    /// </summary>
    /// <param name="requisitionId">The requisition.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The requisition, or why it wasn't submitted.</returns>
    Task<PurchaseRequisitionResult> SubmitAsync(string requisitionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stops a requisition that isn't delivered, letting go of the stock held for its demand. Purchase orders already
    /// made for it are kept: cancel them on their own page.
    /// </summary>
    /// <param name="requisitionId">The requisition.</param>
    /// <param name="reason">Why.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The requisition, or why it wasn't canceled.</returns>
    Task<PurchaseRequisitionResult> CancelAsync(string requisitionId, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Turns the units still to order of submitted requisitions into draft purchase orders: one per supplier, currency
    /// and location, each line keeping the requisition line it is for. A line already on a purchase order is skipped,
    /// so running it again orders nothing twice. With supplier price lists (<see cref="ISupplierPriceService"/>), a line
    /// without a supplier is bought from the supplier with the lowest valid price, each order line costs the supplier's
    /// valid price (else the requisition's estimate) and the order expects its stock after the longest lead time. Lines
    /// still without a supplier are left, with an error.
    /// </summary>
    /// <param name="requisitionIds">The requisitions.</param>
    /// <param name="actor">Who orders them.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The purchase orders made, and the lines left with why.</returns>
    Task<PurchaseRequisitionOrderResult> CreatePurchaseOrdersAsync(IReadOnlyCollection<string> requisitionIds, StockActor actor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Holds for a submitted requisition the units still to order that are in stock at its location, so they are
    /// delivered from stock instead of being bought.
    /// </summary>
    /// <param name="requisitionId">The requisition.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The requisition, or why nothing was held.</returns>
    Task<PurchaseRequisitionResult> ReserveFromStockAsync(string requisitionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Releases the requisition lines a purchase order was for, when it is canceled or deleted: what it did not bring
    /// is to order again, and each requisition moves back to submitted when something is left to order.
    /// </summary>
    /// <param name="order">The purchase order, canceled or deleted.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The requisitions changed.</returns>
    Task<IReadOnlyList<PurchaseRequisition>> ReleaseAsync(PurchaseOrder order, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records units received for requisition lines on purchase orders, holds them for the requisition, and moves
    /// each requisition on.
    /// </summary>
    /// <param name="order">The purchase order the units arrived for.</param>
    /// <param name="lines">The lines received.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The requisitions changed.</returns>
    Task<IReadOnlyList<PurchaseRequisition>> ReceivedAsync(PurchaseOrder order, IReadOnlyList<PurchaseOrderReceiptLine> lines, CancellationToken cancellationToken = default);
}

/// <summary>
/// What a requisition command did.
/// </summary>
/// <param name="Requisition">The requisition.</param>
/// <param name="Errors">Why it was refused.</param>
public sealed record PurchaseRequisitionResult(PurchaseRequisition Requisition, IReadOnlyList<string> Errors)
{
    /// <summary>
    /// Gets whether it was done.
    /// </summary>
    public bool Succeeded => Requisition is not null && Errors.Count == 0;
}

/// <summary>
/// What turning requisitions into purchase orders did.
/// </summary>
/// <param name="PurchaseOrders">The purchase orders made.</param>
/// <param name="Requisitions">The requisitions changed.</param>
/// <param name="Errors">The lines left, with why.</param>
public sealed record PurchaseRequisitionOrderResult(IReadOnlyList<PurchaseOrder> PurchaseOrders, IReadOnlyList<PurchaseRequisition> Requisitions, IReadOnlyList<string> Errors);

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

/// <summary>
/// Registers requisition observers.
/// </summary>
public static class PurchaseRequisitionServiceCollectionExtensions
{
    /// <summary>
    /// Adds an observer of requisitions changing status.
    /// </summary>
    /// <typeparam name="TObserver">The observer.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddPurchaseRequisitionObserver<TObserver>(this IServiceCollection services)
        where TObserver : class, IPurchaseRequisitionObserver
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPurchaseRequisitionObserver, TObserver>());

        return services;
    }
}
