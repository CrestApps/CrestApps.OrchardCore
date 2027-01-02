using System.Security.Claims;
using CrestApps.OrchardCore.Inventory.Core.Models;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Changes stock. Every change to the units on hand is a movement in the ledger. Changes are made in the caller's unit
/// of work and committed with it: stock items are concurrency-checked, so when two changes to one item race, the
/// second commit fails with a <see cref="YesSql.ConcurrencyException"/> and nothing of it is kept; the caller says
/// "try again" or retries.
/// </summary>
public interface IInventoryService
{
    /// <summary>
    /// Records units received (a positive quantity) or a correction (<see cref="StockMovementKind.Adjusted"/>, either
    /// sign).
    /// </summary>
    Task<StockChangeResult> AdjustAsync(string stockItemId, StockMovementKind kind, int quantity, string reason, StockActor actor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records a count: the units on hand become <paramref name="count"/>, and the movement holds the difference.
    /// </summary>
    Task<StockChangeResult> SetCountAsync(string stockItemId, int count, string reason, StockActor actor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records units received or a correction at a location; <see langword="null"/> is the default location.
    /// </summary>
    Task<StockChangeResult> AdjustAsync(string stockItemId, string locationId, StockMovementKind kind, int quantity, string reason, StockActor actor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records a count at a location: its units on hand become <paramref name="count"/>.
    /// </summary>
    Task<StockChangeResult> SetCountAsync(string stockItemId, string locationId, int count, string reason, StockActor actor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves units from one location to another. Only units available at the first location can be moved; the total
    /// on hand doesn't change.
    /// </summary>
    /// <summary>
    /// Puts units of an order that came back into stock: no more of each item than the order bought and hasn't returned
    /// yet, at <paramref name="locationId"/> or, when it's <see langword="null"/>, where they were sold from. Returns
    /// how many went back.
    /// </summary>
    Task<int> RestockAsync(string orderId, IEnumerable<StockRequest> lines, string locationId, string reason, StockActor actor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Uses units up at a location, such as parts fitted on a work order, recording what they were for.
    /// </summary>
    /// <param name="stockItemId">The stock item.</param>
    /// <param name="locationId">The location, such as a van's.</param>
    /// <param name="quantity">How many units, more than zero.</param>
    /// <param name="referenceType">The kind of record they were used for, such as <c>WorkOrder</c>.</param>
    /// <param name="referenceId">The record they were used for.</param>
    /// <param name="reason">Why.</param>
    /// <param name="actor">Who.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The result; it fails when the location doesn't have the units available.</returns>
    Task<StockChangeResult> ConsumeAsync(string stockItemId, string locationId, int quantity, string referenceType, string referenceId, string reason, StockActor actor, CancellationToken cancellationToken = default);

    Task<StockChangeResult> TransferAsync(string stockItemId, string fromLocationId, string toLocationId, int quantity, string reason, StockActor actor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records units of a purchase order received at a location.
    /// </summary>
    Task<StockChangeResult> ReceiveAsync(string stockItemId, string locationId, int quantity, string purchaseOrderId, string reason, StockActor actor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Recomputes the units on hand from the movements, for when the cached count is in doubt.
    /// </summary>
    Task<StockChangeResult> RebuildAsync(string stockItemId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Holds the units an order needs, all of them or none: a counted product short of units, and not allowing
    /// backorders, refuses the whole order. Products that aren't counted are skipped. A hold the order already has is
    /// kept, and runs at least until <paramref name="expiresUtc"/>.
    /// </summary>
    Task<StockReservationResult> ReserveAsync(string orderId, IEnumerable<StockRequest> lines, DateTime expiresUtc, CancellationToken cancellationToken = default);

    /// <summary>
    /// Keeps an order's units held while it is being paid for: the holds it still has last until
    /// <paramref name="expiresUtc"/>, and lines whose hold ran out are held again, all of them or none, like
    /// <see cref="ReserveAsync"/>. A short line is returned as a shortage, so the payment can be refused before the buyer
    /// is charged.
    /// </summary>
    Task<StockReservationResult> RenewHoldsAsync(string orderId, IEnumerable<StockRequest> lines, DateTime expiresUtc, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sells what an order holds once it is paid. Lines with no hold left, because it expired or the order was
    /// replaced, are sold anyway: the order is paid. Those sold over what was left, with backorders not allowed, are
    /// returned as shortages, so staff can be told. Selling an order again changes nothing.
    /// </summary>
    Task<StockReservationResult> CommitAsync(string orderId, IEnumerable<StockRequest> lines, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lets go of what an order still holds. Releasing again changes nothing.
    /// </summary>
    Task<StockReservationResult> ReleaseAsync(string orderId, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Puts what an order sold back into stock, such as when it was refunded or canceled, recording a Returned movement
    /// for each item. Putting an order back again changes nothing.
    /// </summary>
    /// <returns>How many units went back.</returns>
    Task<int> RestockAsync(string orderId, string reason, StockActor actor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lets go of holds past their expiry, and returns how many.
    /// </summary>
    Task<int> ReleaseExpiredAsync(int take, CancellationToken cancellationToken = default);

    /// <summary>
    /// Holds units of a stock item at a location for a demand, such as a purchase requisition: they stay on hand and
    /// are no longer available until released or issued. A hold for a demand never expires.
    /// </summary>
    /// <param name="demand">The demand.</param>
    /// <param name="stockItemId">The stock item.</param>
    /// <param name="locationId">The location; <see langword="null"/> is the default location.</param>
    /// <param name="quantity">How many units, more than zero.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The result; it fails when the location doesn't have the units available.</returns>
    Task<StockChangeResult> ReserveForDemandAsync(CrestApps.OrchardCore.Records.RecordRef demand, string stockItemId, string locationId, int quantity, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lets go of units held for a demand, the oldest holds first.
    /// </summary>
    /// <param name="demand">The demand.</param>
    /// <param name="stockItemId">The stock item, or <see langword="null"/> for every item held for the demand.</param>
    /// <param name="quantity">How many units, or <see langword="null"/> for all of them.</param>
    /// <param name="reason">Why.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many units were let go.</returns>
    Task<int> ReleaseForDemandAsync(CrestApps.OrchardCore.Records.RecordRef demand, string stockItemId, int? quantity, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the holds of a demand, held or ended.
    /// </summary>
    /// <param name="demand">The demand.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The holds.</returns>
    Task<IReadOnlyList<StockReservation>> ListForDemandAsync(CrestApps.OrchardCore.Records.RecordRef demand, CancellationToken cancellationToken = default);
}

/// <summary>
/// Who changed the stock: an administrator, or <see langword="null"/> for the store itself.
/// </summary>
public sealed record StockActor(string Id, string Name)
{
    /// <summary>
    /// The signed-in user making a change.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="fallbackName">The name to record when the user has none, such as for an API client.</param>
    public static StockActor ForUser(ClaimsPrincipal user, string fallbackName = null)
    {
        ArgumentNullException.ThrowIfNull(user);

        return new(user.FindFirstValue(ClaimTypes.NameIdentifier), user.Identity?.Name ?? fallbackName);
    }
}

/// <summary>
/// Units of a product, or one of its variants, that an order needs.
/// </summary>
/// <summary>
/// Units of a product or variant an order needs, and optionally the location it would rather they came from, such as
/// the shop it's picked up at.
/// </summary>
public sealed record StockRequest(string ContentItemId, string VariantId, int Quantity, string LocationId = null);

public sealed class StockChangeResult
{
    public bool Succeeded { get; init; }

    public StockItem Item { get; init; }

    public StockMovement Movement { get; init; }

    public StockChangeError Error { get; init; }

    public static StockChangeResult Success(StockItem item, StockMovement movement = null)
        => new() { Succeeded = true, Item = item, Movement = movement };

    public static StockChangeResult Fail(StockChangeError error)
        => new() { Error = error };
}

public sealed class StockReservationResult
{
    public bool Succeeded
        => Error == StockChangeError.None && Shortages.Count == 0;

    public StockChangeError Error { get; init; }

    /// <summary>
    /// Gets the counted products that didn't have enough units, with how many were available.
    /// </summary>
    public IReadOnlyList<StockShortage> Shortages { get; init; } = [];
}

public sealed record StockShortage(StockItem Item, int Requested, int Available);

public enum StockChangeError
{
    None = 0,
    NotFound = 1,
    InvalidQuantity = 2,

    /// <summary>
    /// Someone else was changing the same stock item; try again.
    /// </summary>
    Busy = 3,

    /// <summary>
    /// A transfer asked for more units than the location has available, or between a location and itself.
    /// </summary>
    NotEnoughAtLocation = 4,
}
