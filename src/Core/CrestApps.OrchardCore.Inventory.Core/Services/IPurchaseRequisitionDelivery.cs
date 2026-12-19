namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Delivers what a requisition holds for its demand: the units taken from stock or received for it leave stock, issued
/// to the demand, with the serial numbers of serialized items.
/// </summary>
public interface IPurchaseRequisitionDelivery
{
    /// <summary>
    /// Delivers the units of a requisition that are ready, under a lock on it. A serialized line needs one serial number
    /// per unit delivered; a serial number already issued is refused.
    /// </summary>
    /// <param name="requisitionId">The requisition.</param>
    /// <param name="serialNumbers">The serial numbers to deliver, by requisition line id.</param>
    /// <param name="actor">Who delivers them.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many units were delivered, and why lines were refused.</returns>
    Task<PurchaseRequisitionDeliveryResult> DeliverAsync(string requisitionId, IReadOnlyDictionary<string, IReadOnlyList<string>> serialNumbers, StockActor actor, CancellationToken cancellationToken = default);
}

/// <summary>
/// What a delivery did.
/// </summary>
/// <param name="Delivered">How many units were delivered.</param>
/// <param name="Errors">Why the delivery was refused; nothing is delivered when there is a reason.</param>
public sealed record PurchaseRequisitionDeliveryResult(int Delivered, IReadOnlyList<string> Errors);

/// <summary>
/// Reads serial numbers typed one per line, or separated by commas or semicolons.
/// </summary>
public static class SerialNumberText
{
    /// <summary>
    /// The longest serial or lot number kept.
    /// </summary>
    public const int MaxLength = 100;

    private static readonly char[] _separators = ['\r', '\n', ',', ';'];

    /// <summary>
    /// Splits text into serial numbers, trimmed, without empty or repeated ones.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The serial numbers, in the order typed.</returns>
    public static IReadOnlyList<string> Split(string text)
        => string.IsNullOrWhiteSpace(text)
            ? []
            : [.. text.Split(_separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(serial => serial.Length is > 0 and <= MaxLength)
                .Distinct(StringComparer.OrdinalIgnoreCase)];
}
