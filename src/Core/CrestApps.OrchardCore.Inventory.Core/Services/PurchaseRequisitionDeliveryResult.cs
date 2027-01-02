namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// What a delivery did.
/// </summary>
/// <param name="Delivered">How many units were delivered.</param>
/// <param name="Errors">Why the delivery was refused; nothing is delivered when there is a reason.</param>
public sealed record PurchaseRequisitionDeliveryResult(int Delivered, IReadOnlyList<string> Errors);
