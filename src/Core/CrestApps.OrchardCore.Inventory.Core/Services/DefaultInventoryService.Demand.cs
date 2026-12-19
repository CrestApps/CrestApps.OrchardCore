using CrestApps.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Records;
using YesSql;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Holds stock for a demand, such as a purchase requisition, instead of an order: the units stay on hand and are no
/// longer available until the hold is released or the units are issued for the demand.
/// </summary>
public sealed partial class DefaultInventoryService
{
    /// <summary>
    /// When a hold for a demand expires: never, so the expired-holds sweep leaves it alone.
    /// </summary>
    public static readonly DateTime DemandHoldExpiresUtc = new(9999, 12, 31, 0, 0, 0, DateTimeKind.Utc);

    public async Task<StockChangeResult> ReserveForDemandAsync(RecordRef demand, string stockItemId, string locationId, int quantity, CancellationToken cancellationToken = default)
    {
        if (demand.IsEmpty || quantity <= 0)
        {
            return StockChangeResult.Fail(StockChangeError.InvalidQuantity);
        }

        var item = string.IsNullOrEmpty(stockItemId) ? null : await _items.FindByIdAsync(stockItemId, cancellationToken);

        if (item is null)
        {
            return StockChangeResult.Fail(StockChangeError.NotFound);
        }

        var level = item.GetLevel(locationId);

        if (level.Available < quantity)
        {
            return StockChangeResult.Fail(StockChangeError.NotEnoughAtLocation);
        }

        var now = _clock.UtcNow;
        var previous = item.Available;
        var reservation = new StockReservation
        {
            ItemId = UniqueId.GenerateId(),
            StockItemId = item.ItemId,
            Demand = demand.ToString(),
            Quantity = quantity,
            LocationId = level.LocationId,
            Status = StockReservationStatus.Held,
            ExpiresUtc = DemandHoldExpiresUtc,
            CreatedUtc = now,
            ModifiedUtc = now,
        };

        level.Reserved += quantity;
        item.SumLevels();
        item.ModifiedUtc = now;

        await SaveReservationAsync(reservation, cancellationToken);
        await UpdateAsync(item, previous, cancellationToken);

        foreach (var observer in _reservationObservers)
        {
            await observer.ReservedAsync(reservation, demand, cancellationToken);
        }

        return StockChangeResult.Success(item);
    }

    public async Task<int> ReleaseForDemandAsync(RecordRef demand, string stockItemId, int? quantity, string reason, CancellationToken cancellationToken = default)
    {
        if (demand.IsEmpty || quantity is <= 0)
        {
            return 0;
        }

        var key = demand.ToString();
        var holds = (await QueryReservations(index => index.Demand == key && index.Status == StockReservationStatus.Held).ListAsync(cancellationToken))
            .Where(hold => string.IsNullOrEmpty(stockItemId) || hold.StockItemId == stockItemId)
            .OrderBy(hold => hold.CreatedUtc)
            .ToArray();
        var left = quantity ?? int.MaxValue;
        var released = 0;
        var now = _clock.UtcNow;

        foreach (var hold in holds)
        {
            if (left <= 0)
            {
                break;
            }

            var take = Math.Min(left, hold.Quantity);

            if (await _items.FindByIdAsync(hold.StockItemId, cancellationToken) is { } item)
            {
                var previous = item.Available;
                var level = item.GetLevel(hold.LocationId);

                level.Reserved = Math.Max(0, level.Reserved - take);
                item.SumLevels();
                item.ModifiedUtc = now;
                await UpdateAsync(item, previous, cancellationToken);
            }

            if (take < hold.Quantity)
            {
                // Part of the hold is let go: the rest stays held.
                hold.Quantity -= take;
            }
            else
            {
                hold.Status = StockReservationStatus.Released;
                hold.ReleaseReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
            }

            hold.ModifiedUtc = now;
            await SaveReservationAsync(hold, cancellationToken);

            foreach (var observer in _reservationObservers)
            {
                await observer.ReleasedAsync(hold, demand, take, cancellationToken);
            }

            left -= take;
            released += take;
        }

        return released;
    }

    public async Task<IReadOnlyList<StockReservation>> ListForDemandAsync(RecordRef demand, CancellationToken cancellationToken = default)
    {
        if (demand.IsEmpty)
        {
            return [];
        }

        var key = demand.ToString();

        return [.. await QueryReservations(index => index.Demand == key).ListAsync(cancellationToken)];
    }
}

/// <summary>
/// Hears about stock held for a demand and let go, in the unit of work that changes it.
/// </summary>
public interface IStockReservationObserver
{
    /// <summary>
    /// Units were held for a demand.
    /// </summary>
    /// <param name="reservation">The hold.</param>
    /// <param name="demand">The demand.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task ReservedAsync(StockReservation reservation, RecordRef demand, CancellationToken cancellationToken = default);

    /// <summary>
    /// Units held for a demand were let go, all of the hold or part of it.
    /// </summary>
    /// <param name="reservation">The hold.</param>
    /// <param name="demand">The demand.</param>
    /// <param name="quantity">How many units were let go.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task ReleasedAsync(StockReservation reservation, RecordRef demand, int quantity, CancellationToken cancellationToken = default);
}
