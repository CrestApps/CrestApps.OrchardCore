using CrestApps.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Locking;
using CrestApps.OrchardCore.Numbering;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.Localization;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// The default <see cref="IPurchaseRequisitionService"/>.
/// </summary>
public sealed class PurchaseRequisitionService : IPurchaseRequisitionService
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromSeconds(60);

    private readonly PurchaseRequisitionManager _requisitions;
    private readonly IPurchaseOrderStore _orders;
    private readonly IInventoryService _inventory;
    private readonly IStockItemStore _items;
    private readonly INumberSequence _numberSequence;
    private readonly IDistributedLock _distributedLock;
    private readonly IClock _clock;
    private readonly IPurchaseRequisitionObserver[] _observers;
    private readonly ISupplierPriceService _prices;
    private readonly IPurchaseCurrencyProvider _currencies;

    internal readonly IStringLocalizer S;

    public PurchaseRequisitionService(
        PurchaseRequisitionManager requisitions,
        IPurchaseOrderStore orders,
        IInventoryService inventory,
        IStockItemStore items,
        INumberSequence numberSequence,
        IDistributedLock distributedLock,
        IClock clock,
        IEnumerable<IPurchaseRequisitionObserver> observers,
        IStringLocalizer<PurchaseRequisitionService> stringLocalizer,
        ISupplierPriceService prices = null,
        IPurchaseCurrencyProvider currencies = null)
    {
        _requisitions = requisitions;
        _orders = orders;
        _inventory = inventory;
        _items = items;
        _numberSequence = numberSequence;
        _distributedLock = distributedLock;
        _clock = clock;
        _observers = observers?.ToArray() ?? [];

        // Registered when the Accounts feature is on: suppliers are then accounts with price lists.
        _prices = prices;
        _currencies = currencies;
        S = stringLocalizer;
    }

    /// <summary>
    /// The name of the lock a requisition is changed under.
    /// </summary>
    /// <param name="requisitionId">The requisition.</param>
    /// <returns>The lock's name.</returns>
    public static string LockName(string requisitionId)
        => $"INVENTORY_REQUISITION_{requisitionId}";

    public Task<PurchaseRequisitionResult> SubmitAsync(string requisitionId, CancellationToken cancellationToken = default)
        => ChangeAsync(requisitionId, async requisition =>
        {
            if (!requisition.IsDraft)
            {
                return S["Only a draft can be submitted."].Value;
            }

            if (requisition.Lines.Count == 0)
            {
                return S["Add what to buy first."].Value;
            }

            requisition.SubmittedUtc = _clock.UtcNow;
            await SetStatusAsync(requisition, PurchaseRequisitionStatus.Submitted, cancellationToken);

            return null;
        }, cancellationToken);

    public Task<PurchaseRequisitionResult> CancelAsync(string requisitionId, string reason, CancellationToken cancellationToken = default)
        => ChangeAsync(requisitionId, async requisition =>
        {
            if (requisition.IsClosed)
            {
                return S["A delivered or canceled requisition can't be canceled."].Value;
            }

            if (!string.IsNullOrWhiteSpace(reason))
            {
                requisition.Note = string.IsNullOrWhiteSpace(requisition.Note) ? reason.Trim() : $"{requisition.Note}\n{reason.Trim()}";
            }

            // What is held for it goes back to stock.
            await _inventory.ReleaseForDemandAsync(Ref(requisition), null, null, S["Requisition {0} was canceled.", requisition.Number], cancellationToken);
            await SetStatusAsync(requisition, PurchaseRequisitionStatus.Canceled, cancellationToken);

            return null;
        }, cancellationToken);

    public async Task<PurchaseRequisitionOrderResult> CreatePurchaseOrdersAsync(IReadOnlyCollection<string> requisitionIds, StockActor actor, CancellationToken cancellationToken = default)
    {
        var ids = (requisitionIds ?? []).Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id.Trim()).Distinct(StringComparer.Ordinal).ToArray();

        if (ids.Length == 0)
        {
            return new PurchaseRequisitionOrderResult([], [], [S["Choose the requisitions to order."].Value]);
        }

        await using var locker = await _distributedLock.LockAllAsync(ids.Select(LockName), _lockTimeout, _lockExpiration);

        if (locker is null)
        {
            return new PurchaseRequisitionOrderResult([], [], [S["The requisitions are being changed by someone else. Try again in a moment."].Value]);
        }

        var errors = new List<string>();
        var groups = new Dictionary<(string Supplier, string Currency, string LocationId), List<(PurchaseRequisition Requisition, PurchaseRequisitionLine Line)>>();
        var requisitions = new List<PurchaseRequisition>();

        // A requisition without a currency is in the site's, which its page shows, and so is the order made for it.
        var defaultCurrency = _currencies is null ? null : await _currencies.GetDefaultAsync(cancellationToken);

        // Re-read inside the lock, oldest first, so lines land on their purchase order in the order they were asked for.
        foreach (var id in ids)
        {
            if (await _requisitions.FindByIdAsync(id, cancellationToken) is not { } requisition)
            {
                errors.Add(S["The requisition {0} doesn't exist.", id].Value);

                continue;
            }

            if (requisition.Status is not (PurchaseRequisitionStatus.Submitted or PurchaseRequisitionStatus.Ordered or PurchaseRequisitionStatus.Received))
            {
                errors.Add(S["Requisition {0} isn't submitted.", requisition.Number].Value);

                continue;
            }

            requisitions.Add(requisition);

            var currency = string.IsNullOrWhiteSpace(requisition.Currency) ? defaultCurrency : requisition.Currency.Trim().ToUpperInvariant();

            foreach (var line in requisition.Lines.Where(line => line.ToOrder > 0))
            {
                // A line without a supplier is bought from the supplier with the lowest valid price, if any prices it.
                if (string.IsNullOrWhiteSpace(line.SupplierAccountId) && string.IsNullOrWhiteSpace(line.Supplier) && _prices is not null &&
                    await _items.FindByIdAsync(line.StockItemId, cancellationToken) is { } item &&
                    await _prices.FindCheapestAsync(item, line.ToOrder, currency, cancellationToken: cancellationToken) is { } cheapest)
                {
                    line.SupplierAccountId = cheapest.Supplier.AccountId;
                    line.Supplier = cheapest.Supplier.Name;
                }

                if (string.IsNullOrWhiteSpace(line.SupplierAccountId) && string.IsNullOrWhiteSpace(line.Supplier))
                {
                    errors.Add(S["Pick a supplier for {0} on requisition {1}.", line.Title, requisition.Number].Value);

                    continue;
                }

                var key = (string.IsNullOrWhiteSpace(line.SupplierAccountId) ? line.Supplier.Trim().ToUpperInvariant() : line.SupplierAccountId, currency ?? string.Empty, requisition.LocationId ?? InventoryConstants.DefaultLocationId);

                if (!groups.TryGetValue(key, out var lines))
                {
                    groups[key] = lines = [];
                }

                lines.Add((requisition, line));
            }
        }

        var now = _clock.UtcNow;
        var orders = new List<PurchaseOrder>();

        foreach (var ((_, orderCurrency, locationId), lines) in groups.OrderBy(group => group.Value[0].Requisition.CreatedUtc))
        {
            var first = lines[0].Line;
            var order = new PurchaseOrder
            {
                ItemId = UniqueId.GenerateId(),
                Number = await PurchaseOrderNumbers.NewAsync(_numberSequence, now, cancellationToken),
                Supplier = first.Supplier,
                SupplierAccountId = first.SupplierAccountId,
                Currency = string.IsNullOrEmpty(orderCurrency) ? null : orderCurrency,
                LocationId = locationId,
                Status = PurchaseOrderStatus.Draft,
                Note = S["For requisitions {0}.", string.Join(", ", lines.Select(entry => entry.Requisition.Number).Distinct(StringComparer.Ordinal))].Value,
                CreatedUtc = now,
                ModifiedUtc = now,
                OwnerId = actor?.Id,
                Author = actor?.Name,
            };

            foreach (var (requisition, line) in lines)
            {
                var orderLine = new PurchaseOrderLine
                {
                    LineId = UniqueId.GenerateId(),
                    StockItemId = line.StockItemId,
                    Title = line.Title,
                    Sku = line.Sku,
                    Ordered = line.ToOrder,
                    UnitCost = line.UnitCost,
                    RequisitionId = requisition.ItemId,
                    RequisitionLineId = line.LineId,
                };

                order.Lines.Add(orderLine);
                line.PurchaseOrderId = order.ItemId;
                line.PurchaseOrderNumber = order.Number;
                line.PurchaseOrderLineId = orderLine.LineId;
            }

            // The supplier's price list prices the lines, a quantity break counting every unit of an item on the order;
            // a line it doesn't price keeps the requisition's estimate. The stock is expected after the longest lead time.
            if (_prices is not null)
            {
                var pricing = await _prices.PriceOrderAsync(order, cancellationToken: cancellationToken);

                if (pricing.LeadTimeDays is { } days)
                {
                    order.ExpectedUtc = DateTime.SpecifyKind(now.Date.AddDays(days).AddHours(12), DateTimeKind.Utc);
                }
            }

            await _orders.CreateAsync(order, cancellationToken);
            orders.Add(order);
        }

        foreach (var requisition in requisitions)
        {
            await RefreshAsync(requisition, cancellationToken);
            await _requisitions.UpdateAsync(requisition, cancellationToken: cancellationToken);
        }

        return new PurchaseRequisitionOrderResult(orders, requisitions, errors);
    }

    public async Task<IReadOnlyList<PurchaseRequisition>> ReleaseAsync(PurchaseOrder order, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        var requisitionIds = order.Lines
            .Select(line => line.RequisitionId)
            .Where(id => !string.IsNullOrEmpty(id))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (requisitionIds.Length == 0)
        {
            return [];
        }

        await using var locker = await _distributedLock.LockAllAsync(requisitionIds.Select(LockName), _lockTimeout, _lockExpiration)
            ?? throw new InvalidOperationException("The requisitions of the purchase order are being changed by someone else.");

        var changed = new List<PurchaseRequisition>();

        foreach (var requisitionId in requisitionIds)
        {
            if (await _requisitions.FindByIdAsync(requisitionId, cancellationToken) is not { } requisition || requisition.Status == PurchaseRequisitionStatus.Canceled)
            {
                continue;
            }

            var released = false;

            // Only the lines still on this order: a line ordered again since keeps its new order.
            foreach (var line in requisition.Lines.Where(line => string.Equals(line.PurchaseOrderId, order.ItemId, StringComparison.Ordinal)))
            {
                line.PurchaseOrderId = null;
                line.PurchaseOrderNumber = null;
                line.PurchaseOrderLineId = null;
                released = true;
            }

            if (!released)
            {
                continue;
            }

            await RefreshAsync(requisition, cancellationToken);
            await _requisitions.UpdateAsync(requisition, cancellationToken: cancellationToken);
            changed.Add(requisition);
        }

        return changed;
    }

    public async Task<IReadOnlyList<PurchaseRequisition>> ReceivedAsync(PurchaseOrder order, IReadOnlyList<PurchaseOrderReceiptLine> lines, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        var received = (lines ?? [])
            .Where(line => line?.Line is { RequisitionId: not null } && line.Received > 0)
            .GroupBy(line => line.Line.RequisitionId, StringComparer.Ordinal)
            .ToArray();

        if (received.Length == 0)
        {
            return [];
        }

        await using var locker = await _distributedLock.LockAllAsync(received.Select(group => LockName(group.Key)), _lockTimeout, _lockExpiration)
            ?? throw new InvalidOperationException("The requisitions of the purchase order are being changed by someone else.");

        var changed = new List<PurchaseRequisition>();

        foreach (var group in received)
        {
            if (await _requisitions.FindByIdAsync(group.Key, cancellationToken) is not { } requisition || requisition.Status == PurchaseRequisitionStatus.Canceled)
            {
                continue;
            }

            foreach (var receipt in group)
            {
                if (requisition.Lines.FirstOrDefault(line => line.LineId == receipt.Line.RequisitionLineId && line.PurchaseOrderId == order.ItemId) is { } line)
                {
                    var arrived = Math.Min(receipt.Received, Math.Max(0, line.Quantity - line.Received));

                    line.Received += arrived;

                    // What arrived for the requisition is held for it until it is delivered.
                    if (arrived > 0)
                    {
                        await _inventory.ReserveForDemandAsync(Ref(requisition), line.StockItemId, order.LocationId, arrived, cancellationToken);
                    }
                }
            }

            await RefreshAsync(requisition, cancellationToken);
            await _requisitions.UpdateAsync(requisition, cancellationToken: cancellationToken);
            changed.Add(requisition);
        }

        return changed;
    }

    public Task<PurchaseRequisitionResult> ReserveFromStockAsync(string requisitionId, CancellationToken cancellationToken = default)
        => ChangeAsync(requisitionId, async requisition =>
        {
            if (requisition.Status is not (PurchaseRequisitionStatus.Submitted or PurchaseRequisitionStatus.Ordered))
            {
                return S["Only a submitted requisition takes stock."].Value;
            }

            var held = 0;

            foreach (var line in requisition.Lines.Where(line => line.ToOrder > 0))
            {
                var result = await TryHoldAsync(requisition, line, cancellationToken);

                held += result;
            }

            if (held == 0)
            {
                return S["None of the items still to order is in stock at {0}.", requisition.LocationId].Value;
            }

            await RefreshAsync(requisition, cancellationToken);

            return null;
        }, cancellationToken);

    // Holds what a line still needs from what is available at the requisition's location.
    private async Task<int> TryHoldAsync(PurchaseRequisition requisition, PurchaseRequisitionLine line, CancellationToken cancellationToken)
    {
        if (await _items.FindByIdAsync(line.StockItemId, cancellationToken) is not { } item)
        {
            return 0;
        }

        var quantity = Math.Min(line.ToOrder, Math.Max(0, item.FindLevel(requisition.LocationId)?.Available ?? 0));

        if (quantity <= 0 || !(await _inventory.ReserveForDemandAsync(Ref(requisition), line.StockItemId, requisition.LocationId, quantity, cancellationToken)).Succeeded)
        {
            return 0;
        }

        line.FromStock += quantity;

        return quantity;
    }

    /// <summary>
    /// The record holds for a requisition are made for.
    /// </summary>
    /// <param name="requisition">The requisition.</param>
    /// <returns>The reference.</returns>
    public static RecordRef Ref(PurchaseRequisition requisition)
        => new(InventoryConstants.RecordKinds.PurchaseRequisition, requisition.ItemId);

    /// <summary>
    /// Gives the status a submitted requisition's lines put it in: delivered when every unit was delivered, received when
    /// every unit is in, ordered when none is left to order, else submitted. A draft or a canceled one keeps its own.
    /// </summary>
    /// <param name="requisition">The requisition.</param>
    /// <returns>The status.</returns>
    public static PurchaseRequisitionStatus StatusOf(PurchaseRequisition requisition)
    {
        ArgumentNullException.ThrowIfNull(requisition);

        if (requisition.Status is PurchaseRequisitionStatus.Draft or PurchaseRequisitionStatus.Canceled || requisition.Lines.Count == 0)
        {
            return requisition.Status;
        }

        if (requisition.Lines.All(line => line.Delivered >= line.Quantity))
        {
            return PurchaseRequisitionStatus.Delivered;
        }

        if (requisition.Lines.All(line => line.FromStock + line.Received >= line.Quantity))
        {
            return PurchaseRequisitionStatus.Received;
        }

        return requisition.Lines.All(line => line.ToOrder == 0) ? PurchaseRequisitionStatus.Ordered : PurchaseRequisitionStatus.Submitted;
    }

    /// <summary>
    /// Moves a requisition to the status its lines put it in, telling the observers when it changes.
    /// </summary>
    /// <param name="requisition">The requisition.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    public Task RefreshAsync(PurchaseRequisition requisition, CancellationToken cancellationToken = default)
        => SetStatusAsync(requisition, StatusOf(requisition), cancellationToken);

    private async Task SetStatusAsync(PurchaseRequisition requisition, PurchaseRequisitionStatus status, CancellationToken cancellationToken)
    {
        var previous = requisition.Status;

        if (previous == status)
        {
            return;
        }

        requisition.Status = status;

        if (status == PurchaseRequisitionStatus.Delivered)
        {
            requisition.DeliveredUtc ??= _clock.UtcNow;
        }

        foreach (var observer in _observers)
        {
            await observer.StatusChangedAsync(requisition, previous, cancellationToken);
        }
    }

    private async Task<PurchaseRequisitionResult> ChangeAsync(string requisitionId, Func<PurchaseRequisition, Task<string>> change, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(requisitionId))
        {
            return new PurchaseRequisitionResult(null, [S["Choose a requisition."].Value]);
        }

        var (locker, locked) = await _distributedLock.TryAcquireLockAsync(LockName(requisitionId), _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return new PurchaseRequisitionResult(null, [S["The requisition is being changed by someone else. Try again in a moment."].Value]);
        }

        await using (locker)
        {
            if (await _requisitions.FindByIdAsync(requisitionId, cancellationToken) is not { } requisition)
            {
                return new PurchaseRequisitionResult(null, [S["The requisition doesn't exist."].Value]);
            }

            var error = await change(requisition);

            if (error is not null)
            {
                return new PurchaseRequisitionResult(requisition, [error]);
            }

            await _requisitions.UpdateAsync(requisition, cancellationToken: cancellationToken);

            return new PurchaseRequisitionResult(requisition, []);
        }
    }
}
