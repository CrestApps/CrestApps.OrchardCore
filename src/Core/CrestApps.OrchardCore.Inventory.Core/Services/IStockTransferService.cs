namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Moves units between locations with their serial numbers: the Transfer form, the API and the AI tool go through it,
/// so a serialized unit is always where its count is. Everything is checked before anything changes, in the caller's
/// unit of work; stock items and serial numbers are concurrency-checked, so a second move or issue of the same serial
/// number racing the first fails when it is committed.
/// </summary>
public interface IStockTransferService
{
    /// <summary>
    /// Moves units between locations. When serial numbers are tracked, a serialized item needs one serial number per
    /// unit, each in stock at the location the units leave; they move with the count, and the move is recorded on each.
    /// </summary>
    /// <param name="transfer">The move.</param>
    /// <param name="actor">Who moves the units.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What moved, or why it was refused.</returns>
    Task<StockTransferResult> TransferAsync(StockTransfer transfer, StockActor actor, CancellationToken cancellationToken = default);
}
