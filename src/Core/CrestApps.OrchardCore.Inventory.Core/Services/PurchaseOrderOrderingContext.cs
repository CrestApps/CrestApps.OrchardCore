using System.Security.Claims;
using CrestApps.OrchardCore.Inventory.Core.Models;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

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
