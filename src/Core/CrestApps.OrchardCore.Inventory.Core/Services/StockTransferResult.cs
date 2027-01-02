namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// What a move did.
/// </summary>
/// <param name="Change">The change of the counts, or <see langword="null"/> when the serial numbers were refused.</param>
/// <param name="Errors">Why the serial numbers were refused; nothing was changed when there is a reason.</param>
public sealed record StockTransferResult(StockChangeResult Change, IReadOnlyList<string> Errors)
{
    /// <summary>
    /// Gets whether the units moved.
    /// </summary>
    public bool Succeeded => Errors.Count == 0 && Change?.Succeeded == true;
}
