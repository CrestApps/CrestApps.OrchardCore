using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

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
