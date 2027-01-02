namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// The purchase requisitions a user may see.
/// </summary>
/// <param name="All">Whether every requisition.</param>
/// <param name="OwnerId">Otherwise, the user whose own requisitions.</param>
public sealed record PurchaseRequisitionScope(bool All, string OwnerId);
