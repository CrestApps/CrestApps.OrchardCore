namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// What a receipt did.
/// </summary>
/// <param name="Received">How many units were received.</param>
/// <param name="Errors">Why the receipt was refused; nothing was received when there is a reason.</param>
public sealed record PurchaseOrderReceiptResult(int Received, IReadOnlyList<string> Errors)
{
    /// <summary>
    /// Gets whether the receipt was refused.
    /// </summary>
    public bool Refused => Errors.Count > 0;
}
