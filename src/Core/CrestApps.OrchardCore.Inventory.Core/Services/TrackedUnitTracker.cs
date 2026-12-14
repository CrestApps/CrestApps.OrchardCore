using CrestApps.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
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
                    var unit = await _store.FindSerialAsync(item.ItemId, serial, cancellationToken);

                    if (unit is null)
                    {
                        errors.Add(S["The serial number {0} of {1} wasn't received.", serial, item.Title].Value);
                    }
                    else if (unit.Status == TrackedUnitStatus.Issued)
                    {
                        errors.Add(S["The serial number {0} of {1} was already issued.", serial, item.Title].Value);
                    }
                    else if (LocationOf(unit.LocationId) != location)
                    {
                        errors.Add(S["The serial number {0} of {1} is at another location.", serial, item.Title].Value);
                    }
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
                AccountId = issue.AccountId,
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
