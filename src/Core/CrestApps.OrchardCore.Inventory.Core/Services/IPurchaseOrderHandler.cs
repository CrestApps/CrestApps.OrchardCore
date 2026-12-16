using System.Security.Claims;
using CrestApps.OrchardCore.Inventory.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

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

/// <summary>
/// A purchase order being marked ordered.
/// </summary>
public sealed class PurchaseOrderOrderingContext
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PurchaseOrderOrderingContext"/> class.
    /// </summary>
    /// <param name="order">The purchase order.</param>
    /// <param name="user">Who marks it ordered.</param>
    public PurchaseOrderOrderingContext(PurchaseOrder order, ClaimsPrincipal user)
    {
        Order = order;
        User = user;
    }

    /// <summary>
    /// Gets the purchase order.
    /// </summary>
    public PurchaseOrder Order { get; }

    /// <summary>
    /// Gets who marks it ordered.
    /// </summary>
    public ClaimsPrincipal User { get; }

    /// <summary>
    /// Gets whether a handler holds the order for an approval: it becomes
    /// <see cref="PurchaseOrderStatus.PendingApproval"/> instead of ordered.
    /// </summary>
    public bool NeedsApproval { get; private set; }

    /// <summary>
    /// Holds the order for an approval.
    /// </summary>
    public void RequireApproval()
        => NeedsApproval = true;
}

/// <summary>
/// Takes part in stock received for a purchase order: it can refuse a line before anything is received, such as one
/// whose serial numbers are missing, and learns what was received after.
/// </summary>
public interface IPurchaseOrderReceiptHandler
{
    /// <summary>
    /// Checks the lines about to be received; nothing is received when a line is refused.
    /// </summary>
    /// <param name="context">The receipt.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task ReceivingAsync(PurchaseOrderReceiptContext context, CancellationToken cancellationToken = default);

    /// <summary>
    /// Learns what was received, in the receipt's unit of work.
    /// </summary>
    /// <param name="context">The receipt, with what each line received.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task ReceivedAsync(PurchaseOrderReceiptContext context, CancellationToken cancellationToken = default);
}

/// <summary>
/// Units of a purchase order's line arriving, with the serial numbers or the lot they came with.
/// </summary>
public sealed class PurchaseOrderReceiptLine
{
    /// <summary>
    /// Gets or sets the line's id.
    /// </summary>
    public string LineId { get; set; }

    /// <summary>
    /// Gets or sets how many units arrived.
    /// </summary>
    public int Quantity { get; set; }

    /// <summary>
    /// Gets or sets the serial numbers of the units, one per unit, for a serialized item.
    /// </summary>
    public IReadOnlyList<string> SerialNumbers { get; set; } = [];

    /// <summary>
    /// Gets or sets the lot the units came in, for a lot-tracked item.
    /// </summary>
    public string LotNumber { get; set; }

    /// <summary>
    /// Gets or sets the last day the lot may be used, or <see langword="null"/>.
    /// </summary>
    public DateOnly? LotExpiresOn { get; set; }

    /// <summary>
    /// Gets or sets the line of the purchase order, filled in by the receiver.
    /// </summary>
    public PurchaseOrderLine Line { get; set; }

    /// <summary>
    /// Gets or sets how many units were received, filled in by the receiver once they are.
    /// </summary>
    public int Received { get; set; }
}

/// <summary>
/// A receipt of stock for a purchase order.
/// </summary>
public sealed class PurchaseOrderReceiptContext
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PurchaseOrderReceiptContext"/> class.
    /// </summary>
    /// <param name="order">The purchase order.</param>
    /// <param name="lines">The lines arriving.</param>
    /// <param name="actor">Who receives them.</param>
    public PurchaseOrderReceiptContext(PurchaseOrder order, IReadOnlyList<PurchaseOrderReceiptLine> lines, StockActor actor)
    {
        Order = order;
        Lines = lines;
        Actor = actor;
    }

    /// <summary>
    /// Gets the purchase order.
    /// </summary>
    public PurchaseOrder Order { get; }

    /// <summary>
    /// Gets the lines arriving.
    /// </summary>
    public IReadOnlyList<PurchaseOrderReceiptLine> Lines { get; }

    /// <summary>
    /// Gets who receives them.
    /// </summary>
    public StockActor Actor { get; }

    /// <summary>
    /// Gets why the receipt was refused; nothing is received when there is a reason.
    /// </summary>
    public List<string> Errors { get; } = [];

    /// <summary>
    /// Refuses the receipt.
    /// </summary>
    /// <param name="reason">Why.</param>
    public void Refuse(string reason)
        => Errors.Add(reason);
}

/// <summary>
/// Registers purchase order handlers.
/// </summary>
public static class PurchaseOrderHandlerServiceCollectionExtensions
{
    /// <summary>
    /// Adds a handler of purchase orders being marked ordered.
    /// </summary>
    /// <typeparam name="THandler">The handler.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddPurchaseOrderHandler<THandler>(this IServiceCollection services)
        where THandler : class, IPurchaseOrderHandler
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPurchaseOrderHandler, THandler>());

        return services;
    }

    /// <summary>
    /// Adds a handler of stock received for purchase orders.
    /// </summary>
    /// <typeparam name="THandler">The handler.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddPurchaseOrderReceiptHandler<THandler>(this IServiceCollection services)
        where THandler : class, IPurchaseOrderReceiptHandler
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPurchaseOrderReceiptHandler, THandler>());

        return services;
    }
}
