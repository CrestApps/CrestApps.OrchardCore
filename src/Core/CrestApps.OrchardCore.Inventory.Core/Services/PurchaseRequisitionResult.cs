using CrestApps.OrchardCore.Inventory.Core.Models;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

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
