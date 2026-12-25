using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Endpoints;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Records;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Inventory.Tracking;

/// <summary>
/// The serial numbers of the serialized items an order sells (plan M16): the units leave stock when the order ships,
/// or when it is paid for an order nobody ships, issued to the order line and the buyer, so a unit delivered becomes
/// the customer's asset, and they come back to stock when the order is returned or canceled with its stock put back.
/// The count on hand already went when the order was paid; only the serial numbers move here.
/// </summary>
internal sealed class SerialOrderSales
{
    private readonly IStockItemStore _items;
    private readonly TrackedUnitStore _units;
    private readonly TrackedUnitTracker _tracker;
    private readonly IStockIssueService _issues;
    private readonly ISession _session;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    public SerialOrderSales(
        IStockItemStore items,
        TrackedUnitStore units,
        TrackedUnitTracker tracker,
        IStockIssueService issues,
        ISession session,
        ILogger<SerialOrderSales> logger,
        IStringLocalizer<SerialOrderSales> stringLocalizer)
    {
        _items = items;
        _units = units;
        _tracker = tracker;
        _issues = issues;
        _session = session;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the serial numbers of orders when Serial and Lot Tracking is on, or <see langword="null"/> when it is off:
    /// the order integration registers the handlers with Orders, whatever features are on.
    /// </summary>
    /// <param name="serviceProvider">The services of the unit of work.</param>
    /// <returns>The serial numbers of orders, or <see langword="null"/>.</returns>
    public static SerialOrderSales Find(IServiceProvider serviceProvider)
        => serviceProvider.GetService<TrackedUnitTracker>() is null ? null : serviceProvider.GetService<SerialOrderSales>();

    /// <summary>
    /// Gets the record an order's units are issued for.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <returns>The record.</returns>
    public static RecordRef Ref(Order order)
        => new(OrderConstants.RecordKind, order.ItemId);

    /// <summary>
    /// Finds the serialized stock item an order line sells; a bundle's parts and items that aren't serialized have none.
    /// </summary>
    /// <param name="line">The order line.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The stock item, or <see langword="null"/>.</returns>
    public async Task<StockItem> FindSerializedAsync(OrderLine line, CancellationToken cancellationToken = default)
    {
        if (line is null || line.BundleItems is { Count: > 0 } || string.IsNullOrEmpty(line.ContentItemId))
        {
            return null;
        }

        var item = await _items.FindAsync(line.ContentItemId, line.VariantId, cancellationToken: cancellationToken);

        return item?.Tracking == StockTracking.Serial ? item : null;
    }

    /// <summary>
    /// Gets the locations an order's units of an item were sold from: where they were held and sold, else the order's
    /// own location, such as the shop it is picked up at; nothing means anywhere.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="stockItemId">The stock item.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The locations.</returns>
    public async Task<IReadOnlyList<string>> SoldFromAsync(Order order, string stockItemId, CancellationToken cancellationToken = default)
    {
        var orderId = order.ItemId;
        var holds = await _session.Query<StockReservation, StockReservationIndex>(index => index.OrderId == orderId && index.StockItemId == stockItemId, collection: InventoryConstants.CollectionName)
            .ListAsync(cancellationToken);

        var locations = holds
            .Where(hold => hold.Status == StockReservationStatus.Committed)
            .Select(hold => LocationOf(hold.LocationId))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (locations.Count == 0 && (order.LocationId ?? order.Shipping?.LocationId) is { Length: > 0 } own)
        {
            locations.Add(own);
        }

        return locations;
    }

    /// <summary>
    /// Counts the units of an order line issued by serial number and not back.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="lineId">The order line.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many.</returns>
    public async Task<int> CountIssuedAsync(Order order, string lineId, CancellationToken cancellationToken = default)
        => (await _units.ListIssuedForAsync(Ref(order), cancellationToken))
            .Count(unit => unit.Kind == StockTracking.Serial && unit.Status == TrackedUnitStatus.Issued && unit.Issues is { Count: > 0 } issues && issues[^1].LineId == lineId);

    /// <summary>
    /// Picks the serial numbers received first, in stock where the order's units were sold from and not among those
    /// left out.
    /// </summary>
    /// <param name="item">The stock item.</param>
    /// <param name="soldFrom">The locations, or nothing for anywhere.</param>
    /// <param name="quantity">How many.</param>
    /// <param name="leaveOut">Serial numbers already taken, in upper case.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The serial numbers, maybe fewer than asked.</returns>
    public async Task<IReadOnlyList<string>> PickOldestAsync(StockItem item, IReadOnlyList<string> soldFrom, int quantity, ISet<string> leaveOut, CancellationToken cancellationToken = default)
    {
        if (quantity <= 0)
        {
            return [];
        }

        var found = await _units.ListSerialsInStockAsync(item.ItemId, soldFrom, null, quantity + (leaveOut?.Count ?? 0), cancellationToken);

        return [.. found
            .Where(unit => leaveOut is null || !leaveOut.Contains(TrackedUnitIndexProvider.Normalize(unit.Number)))
            .Take(quantity)
            .Select(unit => unit.Number)];
    }

    /// <summary>
    /// Checks the serial numbers of an order line about to leave: each in stock, where the order's units were sold
    /// from, chosen once and not set aside for another of the order's shipments.
    /// </summary>
    /// <param name="item">The stock item.</param>
    /// <param name="serials">The serial numbers.</param>
    /// <param name="soldFrom">The locations, or nothing for anywhere.</param>
    /// <param name="setAside">Serial numbers in the order's other shipments still to leave, in upper case.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Why they are refused, or nothing.</returns>
    public async Task<IReadOnlyList<string>> CheckAsync(StockItem item, IReadOnlyList<string> serials, IReadOnlyList<string> soldFrom, ISet<string> setAside, CancellationToken cancellationToken = default)
    {
        var errors = new List<string>();

        if (serials.Select(TrackedUnitIndexProvider.Normalize).Distinct(StringComparer.Ordinal).Count() != serials.Count)
        {
            errors.Add(S["A serial number of {0} is entered twice.", item.Title]);
        }

        foreach (var serial in serials)
        {
            var unit = await _units.FindSerialAsync(item.ItemId, serial, cancellationToken);

            if (unit is null)
            {
                errors.Add(S["The serial number {0} of {1} wasn't received.", serial, item.Title]);
            }
            else if (unit.Status == TrackedUnitStatus.Issued)
            {
                errors.Add(S["The serial number {0} of {1} was already issued.", serial, item.Title]);
            }
            else if (soldFrom.Count > 0 && !soldFrom.Contains(LocationOf(unit.LocationId), StringComparer.Ordinal))
            {
                errors.Add(S["The serial number {0} of {1} isn't at the location the order is sold from.", serial, item.Title]);
            }
            else if (setAside?.Contains(TrackedUnitIndexProvider.Normalize(serial)) == true)
            {
                errors.Add(S["The serial number {0} of {1} is in another shipment of the order.", serial, item.Title]);
            }
        }

        return errors;
    }

    /// <summary>
    /// Issues the serial numbers of an order line to the order and its buyer, from the location each is at. The count
    /// on hand isn't taken again: it went when the order was paid.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="line">The order line.</param>
    /// <param name="item">The stock item.</param>
    /// <param name="serials">The serial numbers.</param>
    /// <param name="reason">Why.</param>
    /// <param name="actor">Who.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Why some were refused, or nothing.</returns>
    public async Task<IReadOnlyList<string>> IssueAsync(Order order, OrderLine line, StockItem item, IReadOnlyList<string> serials, string reason, StockActor actor, CancellationToken cancellationToken = default)
    {
        var errors = new List<string>();
        var byLocation = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        foreach (var serial in serials ?? [])
        {
            var unit = await _units.FindSerialAsync(item.ItemId, serial, cancellationToken);
            var location = LocationOf(unit?.LocationId);

            if (!byLocation.TryGetValue(location, out var group))
            {
                byLocation[location] = group = [];
            }

            group.Add(serial);
        }

        foreach (var (location, group) in byLocation)
        {
            var result = await _issues.IssueAsync(new StockIssue
            {
                StockItemId = item.ItemId,
                LocationId = location,
                Quantity = group.Count,
                SerialNumbers = group,
                IssuedFor = Ref(order),
                LineId = line.LineId,
                AccountId = order.AccountId,
                UserId = order.UserId,
                StockAlreadyTaken = true,
                Reason = reason,
            }, actor, cancellationToken);

            errors.AddRange(result.Errors);
        }

        if (errors.Count > 0 && _logger.IsEnabled(LogLevel.Warning))
        {
            _logger.LogWarning("Serial numbers of the order '{OrderId}' weren't issued: {Errors}", order.ItemId, string.Join(" ", errors));
        }

        return errors;
    }

    /// <summary>
    /// Issues the serial numbers of the order's serialized lines that aren't issued yet, the units received first, for
    /// an order nobody ships, such as one paid at the counter.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="reason">Why.</param>
    /// <param name="actor">Who.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    public async Task IssueOldestAsync(Order order, string reason, StockActor actor, CancellationToken cancellationToken = default)
    {
        foreach (var line in order.Lines ?? [])
        {
            if (line.Quantity <= 0 || await FindSerializedAsync(line, cancellationToken) is not { } item)
            {
                continue;
            }

            var left = line.Quantity - await CountIssuedAsync(order, line.LineId, cancellationToken);

            if (left <= 0)
            {
                continue;
            }

            var serials = await PickOldestAsync(item, await SoldFromAsync(order, item.ItemId, cancellationToken), left, null, cancellationToken);

            await IssueAsync(order, line, item, serials, reason, actor, cancellationToken);
        }
    }

    /// <summary>
    /// Puts serial numbers issued for an order back in stock.
    /// </summary>
    /// <param name="order">The order.</param>
    /// <param name="stockItemId">The stock item, or <see langword="null"/> for every item.</param>
    /// <param name="lineId">The order line, or <see langword="null"/> for every line.</param>
    /// <param name="serials">The serial numbers that came back, or <see langword="null"/> to take the last issued.</param>
    /// <param name="quantity">How many, when no serial number is given, or <see langword="null"/> for all.</param>
    /// <param name="locationId">Where they go back, or <see langword="null"/> for where each left.</param>
    /// <param name="reason">Why.</param>
    /// <param name="actor">Who.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The units put back.</returns>
    public Task<IReadOnlyList<TrackedUnit>> ReturnAsync(Order order, string stockItemId, string lineId, IReadOnlyCollection<string> serials, int? quantity, string locationId, string reason, StockActor actor, CancellationToken cancellationToken = default)
        => _tracker.ReturnAsync(Ref(order), stockItemId, lineId, serials, quantity, locationId, reason, actor, cancellationToken);

    /// <summary>
    /// Gets the address of the picker's search of an item's serial numbers where the order's units were sold from.
    /// </summary>
    /// <param name="links">The link generator.</param>
    /// <param name="httpContext">The current request.</param>
    /// <param name="item">The stock item.</param>
    /// <param name="soldFrom">The locations.</param>
    /// <returns>The address.</returns>
    public static string SearchUrl(LinkGenerator links, HttpContext httpContext, StockItem item, IReadOnlyList<string> soldFrom)
        => SerialNumberSearchEndpoints.GetSearchUrl(links, httpContext, item.ItemId, soldFrom.Count == 1 ? soldFrom[0] : null);

    private static string LocationOf(string locationId)
        => string.IsNullOrEmpty(locationId) ? InventoryConstants.DefaultLocationId : locationId;
}
