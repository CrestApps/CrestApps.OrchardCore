using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Units moved from one location to another, such as onto a technician's van.
/// </summary>
public sealed class StockTransfer
{
    /// <summary>
    /// Gets or sets the stock item.
    /// </summary>
    public string StockItemId { get; set; }

    /// <summary>
    /// Gets or sets the location the units leave.
    /// </summary>
    public string FromLocationId { get; set; }

    /// <summary>
    /// Gets or sets the location the units go to.
    /// </summary>
    public string ToLocationId { get; set; }

    /// <summary>
    /// Gets or sets how many units.
    /// </summary>
    public int Quantity { get; set; }

    /// <summary>
    /// Gets or sets the serial numbers of the units, one per unit, for a serialized item when serial numbers are
    /// tracked.
    /// </summary>
    public IReadOnlyList<string> SerialNumbers { get; set; } = [];

    /// <summary>
    /// Gets or sets why.
    /// </summary>
    public string Reason { get; set; }
}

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

/// <summary>
/// Registers the moving of stock between locations.
/// </summary>
public static class StockTransferServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="IStockTransferService"/>.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddStockTransfer(this IServiceCollection services)
    {
        services.TryAddScoped<IStockTransferService, StockTransferService>();

        return services;
    }
}
