using CrestApps.Core;
using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Serial and lot tracking (plan M16): a serialized item is received with one serial number per unit and issued by
/// them, each serial number once; a lot-tracked item is received into a lot and issued from it, or from the oldest
/// lots first. Registered by the Serial and Lot Tracking feature as the <see cref="IStockUnitTracker"/> and a
/// purchase order receipt handler.
/// </summary>
public sealed class TrackedUnitTracker : IStockUnitTracker, IPurchaseOrderReceiptHandler
{
    private readonly TrackedUnitStore _store;
    private readonly TrackedUnitManager _manager;
    private readonly IStockItemStore _items;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    public TrackedUnitTracker(TrackedUnitStore store, TrackedUnitManager manager, IStockItemStore items, IClock clock, IStringLocalizer<TrackedUnitTracker> stringLocalizer)
    {
        _store = store;
        _manager = manager;
        _items = items;
        _clock = clock;
        S = stringLocalizer;
    }

    public async Task<IReadOnlyList<string>> ValidateIssueAsync(StockItem item, StockIssue issue, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(issue);

        var errors = new List<string>();
        var location = LocationOf(issue.LocationId);

        switch (item.Tracking)
        {
            case StockTracking.Serial:
                // Nobody picked the units: the ones received first at the location go.
                if (issue.PickOldestFirst && (issue.SerialNumbers ?? []).Count == 0 && issue.Quantity > 0)
                {
                    issue.SerialNumbers = [.. (await _store.ListSerialsInStockAsync(item.ItemId, [location], null, issue.Quantity, cancellationToken)).Select(unit => unit.Number)];
                }

                var serials = issue.SerialNumbers ?? [];

                if (serials.Count != issue.Quantity)
                {
                    errors.Add(S["Enter the serial numbers of the {0} units of {1}.", issue.Quantity, item.Title].Value);
                }

                if (serials.Distinct(StringComparer.OrdinalIgnoreCase).Count() != serials.Count)
                {
                    errors.Add(S["A serial number of {0} is entered twice.", item.Title].Value);
                }

                foreach (var serial in serials)
                {
                    errors.AddRange(Check(await _store.FindSerialAsync(item.ItemId, serial, cancellationToken), item, serial, location));
                }

                break;

            case StockTracking.Lot when !string.IsNullOrWhiteSpace(issue.LotNumber):
                var lot = await _store.FindLotAsync(item.ItemId, location, issue.LotNumber, cancellationToken);

                if (lot is null || lot.Remaining < issue.Quantity)
                {
                    errors.Add(S["The lot {0} of {1} doesn't have {2} units left.", issue.LotNumber.Trim(), item.Title, issue.Quantity].Value);
                }

                break;
        }

        return errors;
    }

    public async Task<IReadOnlyList<TrackedUnit>> IssueAsync(StockItem item, StockIssue issue, StockActor actor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(issue);

        var location = LocationOf(issue.LocationId);
        var now = _clock.UtcNow;
        var issued = new List<TrackedUnit>();

        void Take(TrackedUnit unit, int quantity)
        {
            unit.Issued += quantity;
            unit.Status = unit.Issued >= unit.Quantity ? TrackedUnitStatus.Issued : TrackedUnitStatus.InStock;
            unit.Issues.Add(new TrackedUnitIssue
            {
                IssuedFor = issue.IssuedFor,
                LineId = issue.LineId,
                AccountId = issue.AccountId,
                UserId = issue.UserId,
                LocationId = LocationOf(unit.LocationId),
                Quantity = quantity,
                Utc = now,
                ActorName = actor?.Name,
                Reason = string.IsNullOrWhiteSpace(issue.Reason) ? null : issue.Reason.Trim(),
            });
            issued.Add(unit);
        }

        switch (item.Tracking)
        {
            case StockTracking.Serial:
                foreach (var serial in issue.SerialNumbers ?? [])
                {
                    if (await _store.FindSerialAsync(item.ItemId, serial, cancellationToken) is { Status: TrackedUnitStatus.InStock } unit)
                    {
                        Take(unit, 1);
                    }
                }

                break;

            case StockTracking.Lot:
                var left = issue.Quantity;
                var lots = string.IsNullOrWhiteSpace(issue.LotNumber)
                    ? await _store.ListLotsInStockAsync(item.ItemId, location, cancellationToken)
                    : [await _store.FindLotAsync(item.ItemId, location, issue.LotNumber, cancellationToken)];

                // The oldest lots first; units received before the item was tracked have no lot.
                foreach (var lot in lots.Where(lot => lot is not null && lot.Remaining > 0))
                {
                    var take = Math.Min(left, lot.Remaining);

                    Take(lot, take);
                    left -= take;

                    if (left == 0)
                    {
                        break;
                    }
                }

                break;
        }

        return issued;
    }

    public async Task SaveAsync(IReadOnlyList<TrackedUnit> units, CancellationToken cancellationToken = default)
    {
        foreach (var unit in units ?? [])
        {
            await _manager.UpdateAsync(unit, cancellationToken: cancellationToken);
        }
    }

    public async Task<IReadOnlyList<string>> ValidateTransferAsync(StockItem item, StockTransfer transfer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(transfer);

        if (item.Tracking != StockTracking.Serial)
        {
            return [];
        }

        var errors = new List<string>();
        var serials = transfer.SerialNumbers ?? [];
        var from = LocationOf(transfer.FromLocationId);

        if (serials.Count != transfer.Quantity)
        {
            errors.Add(S["Choose the serial numbers of the {0} units of {1} to move.", transfer.Quantity, item.Title].Value);
        }

        if (serials.Distinct(StringComparer.OrdinalIgnoreCase).Count() != serials.Count)
        {
            errors.Add(S["A serial number of {0} is entered twice.", item.Title].Value);
        }

        foreach (var serial in serials)
        {
            errors.AddRange(Check(await _store.FindSerialAsync(item.ItemId, serial, cancellationToken), item, serial, from));
        }

        return errors;
    }

    public async Task TransferAsync(StockItem item, StockTransfer transfer, StockActor actor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(transfer);

        if (item.Tracking != StockTracking.Serial)
        {
            return;
        }

        var from = LocationOf(transfer.FromLocationId);
        var to = LocationOf(transfer.ToLocationId);
        var now = _clock.UtcNow;

        foreach (var serial in transfer.SerialNumbers ?? [])
        {
            if (await _store.FindSerialAsync(item.ItemId, serial, cancellationToken) is not { Status: TrackedUnitStatus.InStock } unit || LocationOf(unit.LocationId) != from)
            {
                continue;
            }

            unit.LocationId = to;
            unit.Moves ??= [];
            unit.Moves.Add(new TrackedUnitMove
            {
                Kind = TrackedUnitMoveKind.Transferred,
                FromLocationId = from,
                ToLocationId = to,
                Quantity = 1,
                Utc = now,
                ActorName = actor?.Name,
                Reason = string.IsNullOrWhiteSpace(transfer.Reason) ? null : transfer.Reason.Trim(),
            });

            await _manager.UpdateAsync(unit, cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// Puts serialized units issued for a record back in stock, such as the units of an order returned or canceled: the
    /// serial numbers given, or else the units issued last, up to a count. Each comes back to the location given, or to
    /// the one it left, with the return recorded. Lots aren't returned this way.
    /// </summary>
    /// <param name="issuedFor">The record the units were issued for.</param>
    /// <param name="stockItemId">The stock item, or <see langword="null"/> for every item.</param>
    /// <param name="lineId">The line of the record, or <see langword="null"/> for every line.</param>
    /// <param name="serialNumbers">The serial numbers that came back, or <see langword="null"/> or empty to choose them.</param>
    /// <param name="quantity">How many came back when no serial number is given, or <see langword="null"/> for all.</param>
    /// <param name="locationId">The location they come back to, or <see langword="null"/> for the one each left.</param>
    /// <param name="reason">Why.</param>
    /// <param name="actor">Who.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The units put back.</returns>
    public async Task<IReadOnlyList<TrackedUnit>> ReturnAsync(
        RecordRef issuedFor,
        string stockItemId,
        string lineId,
        IReadOnlyCollection<string> serialNumbers,
        int? quantity,
        string locationId,
        string reason,
        StockActor actor,
        CancellationToken cancellationToken = default)
    {
        if (issuedFor.IsEmpty || quantity is <= 0)
        {
            return [];
        }

        var wanted = serialNumbers is { Count: > 0 } ? new HashSet<string>(serialNumbers.Select(TrackedUnitIndexProvider.Normalize).Where(number => number is not null), StringComparer.Ordinal) : null;

        // The units issued last come back first.
        var candidates = (await _store.ListIssuedForAsync(issuedFor, cancellationToken))
            .Where(unit => unit.Kind == StockTracking.Serial && unit.Status == TrackedUnitStatus.Issued && unit.Issues is { Count: > 0 })
            .Where(unit => string.IsNullOrEmpty(stockItemId) || unit.StockItemId == stockItemId)
            .Where(unit => string.IsNullOrEmpty(lineId) || unit.Issues[^1].LineId == lineId)
            .Where(unit => wanted is null || wanted.Contains(TrackedUnitIndexProvider.Normalize(unit.Number)))
            .OrderByDescending(unit => unit.Issues[^1].Utc)
            .Take(wanted is null ? quantity ?? int.MaxValue : int.MaxValue)
            .ToArray();

        var now = _clock.UtcNow;

        foreach (var unit in candidates)
        {
            var issue = unit.Issues[^1];
            var to = LocationOf(locationId ?? issue.LocationId ?? unit.LocationId);

            issue.Returned = Math.Min(issue.Quantity, issue.Returned + 1);
            unit.Issued = Math.Max(0, unit.Issued - 1);
            unit.Status = TrackedUnitStatus.InStock;
            unit.LocationId = to;
            unit.Moves ??= [];
            unit.Moves.Add(new TrackedUnitMove
            {
                Kind = TrackedUnitMoveKind.Returned,
                ToLocationId = to,
                ReturnedFrom = issuedFor,
                Quantity = 1,
                Utc = now,
                ActorName = actor?.Name,
                Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
            });

            await _manager.UpdateAsync(unit, cancellationToken: cancellationToken);
        }

        return candidates;
    }

    public async Task ReceivingAsync(PurchaseOrderReceiptContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var line in context.Lines)
        {
            if (await _items.FindByIdAsync(line.Line.StockItemId, cancellationToken) is not { } item)
            {
                continue;
            }

            switch (item.Tracking)
            {
                case StockTracking.Serial:
                    var serials = line.SerialNumbers ?? [];

                    if (serials.Count != line.Quantity)
                    {
                        context.Refuse(S["Enter the serial numbers of the {0} units of {1} that arrived.", line.Quantity, item.Title]);

                        continue;
                    }

                    if (serials.Distinct(StringComparer.OrdinalIgnoreCase).Count() != serials.Count)
                    {
                        context.Refuse(S["A serial number of {0} is entered twice.", item.Title]);

                        continue;
                    }

                    foreach (var serial in serials)
                    {
                        if (serial.Length > SerialNumberText.MaxLength)
                        {
                            context.Refuse(S["The serial number {0} is longer than {1} characters.", serial, SerialNumberText.MaxLength]);
                        }
                        else if (await _store.FindSerialAsync(item.ItemId, serial, cancellationToken) is not null)
                        {
                            context.Refuse(S["The serial number {0} of {1} was already received.", serial, item.Title]);
                        }
                    }

                    break;

                case StockTracking.Lot when string.IsNullOrWhiteSpace(line.LotNumber):
                    context.Refuse(S["Enter the lot of {0} that arrived.", item.Title]);

                    break;
            }
        }
    }

    public async Task ReceivedAsync(PurchaseOrderReceiptContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var now = _clock.UtcNow;

        foreach (var line in context.Lines.Where(line => line.Received > 0))
        {
            if (await _items.FindByIdAsync(line.Line.StockItemId, cancellationToken) is not { Tracking: not StockTracking.None } item)
            {
                continue;
            }

            if (item.Tracking == StockTracking.Serial)
            {
                foreach (var serial in (line.SerialNumbers ?? []).Take(line.Received))
                {
                    await CreateAsync(item, context.Order, StockTracking.Serial, serial, 1, null, now, cancellationToken);
                }

                continue;
            }

            var location = LocationOf(context.Order.LocationId);

            if (await _store.FindLotAsync(item.ItemId, location, line.LotNumber, cancellationToken) is { } lot)
            {
                lot.Quantity += line.Received;
                lot.Status = TrackedUnitStatus.InStock;
                lot.ExpiresOn ??= line.LotExpiresOn;
                await _manager.UpdateAsync(lot, cancellationToken: cancellationToken);
            }
            else
            {
                await CreateAsync(item, context.Order, StockTracking.Lot, line.LotNumber, line.Received, line.LotExpiresOn, now, cancellationToken);
            }
        }
    }

    private async Task CreateAsync(StockItem item, PurchaseOrder order, StockTracking kind, string number, int quantity, DateOnly? expiresOn, DateTime now, CancellationToken cancellationToken)
    {
        var unit = await _manager.NewAsync(cancellationToken: cancellationToken);

        unit.ItemId ??= UniqueId.GenerateId();
        unit.StockItemId = item.ItemId;
        unit.Title = item.Title;
        unit.Sku = item.Sku;
        unit.Kind = kind;
        unit.Number = number?.Trim();
        unit.Quantity = quantity;
        unit.LocationId = LocationOf(order.LocationId);
        unit.ExpiresOn = expiresOn;
        unit.PurchaseOrderId = order.ItemId;
        unit.PurchaseOrderNumber = order.Number;
        unit.ReceivedUtc = now;

        await _manager.CreateAsync(unit, cancellationToken);
    }

    // A serial number leaves a location only when it is in stock there: never twice, never from where it isn't.
    private IEnumerable<string> Check(TrackedUnit unit, StockItem item, string serial, string location)
    {
        if (unit is null)
        {
            yield return S["The serial number {0} of {1} wasn't received.", serial, item.Title].Value;
        }
        else if (unit.Status == TrackedUnitStatus.Issued)
        {
            yield return S["The serial number {0} of {1} was already issued.", serial, item.Title].Value;
        }
        else if (LocationOf(unit.LocationId) != location)
        {
            yield return S["The serial number {0} of {1} is at another location.", serial, item.Title].Value;
        }
    }

    private static string LocationOf(string locationId)
        => string.IsNullOrEmpty(locationId) ? InventoryConstants.DefaultLocationId : locationId;
}

/// <summary>
/// Registers serial and lot tracking.
/// </summary>
public static class StockTrackingServiceCollectionExtensions
{
    /// <summary>
    /// Registers the tracked unit store and manager, the tracker of issues and receipts, and the issue of stock. The
    /// feature that imports tracked units registers their rules (<c>TrackedUnitHandler</c>), so a recipe and the editor
    /// check the same set.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddStockTrackingCore(this IServiceCollection services)
    {
        services.TryAddScoped<TrackedUnitStore>();
        services.TryAddScoped<TrackedUnitManager>();
        services.TryAddScoped<CrestApps.Core.Services.ICatalogManager<TrackedUnit>>(serviceProvider => serviceProvider.GetRequiredService<TrackedUnitManager>());
        services.TryAddScoped<TrackedUnitTracker>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IStockUnitTracker, TrackedUnitTracker>(serviceProvider => serviceProvider.GetRequiredService<TrackedUnitTracker>()));
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IPurchaseOrderReceiptHandler, TrackedUnitTracker>(serviceProvider => serviceProvider.GetRequiredService<TrackedUnitTracker>()));
        services.AddStockIssue();

        return services;
    }
}
