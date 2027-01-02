using CrestApps.OrchardCore.Inventory.Core.Models;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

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
