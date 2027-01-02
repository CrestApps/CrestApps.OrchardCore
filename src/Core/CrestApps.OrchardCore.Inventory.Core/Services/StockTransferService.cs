namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// The default <see cref="IStockTransferService"/>.
/// </summary>
public sealed class StockTransferService : IStockTransferService
{
    private readonly IInventoryService _inventory;
    private readonly IStockItemStore _items;
    private readonly IStockUnitTracker[] _trackers;

    public StockTransferService(IInventoryService inventory, IStockItemStore items, IEnumerable<IStockUnitTracker> trackers)
    {
        _inventory = inventory;
        _items = items;
        _trackers = trackers?.ToArray() ?? [];
    }

    public async Task<StockTransferResult> TransferAsync(StockTransfer transfer, StockActor actor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(transfer);

        if (transfer.Quantity > 0 && _trackers.Length > 0 &&
            !string.IsNullOrEmpty(transfer.StockItemId) && await _items.FindByIdAsync(transfer.StockItemId, cancellationToken) is { } item)
        {
            var errors = new List<string>();

            foreach (var tracker in _trackers)
            {
                errors.AddRange(await tracker.ValidateTransferAsync(item, transfer, cancellationToken));
            }

            if (errors.Count > 0)
            {
                return new StockTransferResult(null, errors);
            }
        }

        var change = await _inventory.TransferAsync(transfer.StockItemId, transfer.FromLocationId, transfer.ToLocationId, transfer.Quantity, transfer.Reason, actor, cancellationToken);

        if (!change.Succeeded)
        {
            return new StockTransferResult(change, []);
        }

        foreach (var tracker in _trackers)
        {
            await tracker.TransferAsync(change.Item, transfer, actor, cancellationToken);
        }

        return new StockTransferResult(change, []);
    }
}
