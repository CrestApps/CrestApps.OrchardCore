using CrestApps.OrchardCore.Inventory.Core.Models;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// What turning requisitions into purchase orders did.
/// </summary>
/// <param name="PurchaseOrders">The purchase orders made.</param>
/// <param name="Requisitions">The requisitions changed.</param>
/// <param name="Errors">The lines left, with why.</param>
public sealed record PurchaseRequisitionOrderResult(IReadOnlyList<PurchaseOrder> PurchaseOrders, IReadOnlyList<PurchaseRequisition> Requisitions, IReadOnlyList<string> Errors);
