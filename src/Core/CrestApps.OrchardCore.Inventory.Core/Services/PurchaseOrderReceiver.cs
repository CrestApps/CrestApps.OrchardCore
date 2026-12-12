using CrestApps.OrchardCore.Inventory.Core.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Receives a purchase order's stock: each line's units arriving are added to stock at the order's location, never
/// more than are still to come, and the order is received once nothing is. The receipt handlers can refuse a receipt
/// before anything is received, such as one missing the serial numbers of a serialized item, and learn what was
/// received after.
/// </summary>
public sealed class PurchaseOrderReceiver
{
    private readonly IInventoryService _inventory;
    private readonly IPurchaseOrderStore _orders;
    private readonly IClock _clock;
    private readonly IPurchaseOrderReceiptHandler[] _handlers;

    public PurchaseOrderReceiver(IInventoryService inventory, IPurchaseOrderStore orders, IClock clock, IEnumerable<IPurchaseOrderReceiptHandler> handlers = null)
    {
        _inventory = inventory;
        _orders = orders;
        _clock = clock;
        _handlers = handlers?.ToArray() ?? [];
    }

    /// <summary>
    /// Receives units of the order's lines, by line id, and returns how many were received.
    /// </summary>
    public async Task<int> ReceiveAsync(PurchaseOrder order, IReadOnlyDictionary<string, int> quantities, StockActor actor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        if (quantities is null)
        {
            return 0;
        }

        var result = await ReceiveAsync(order, [.. quantities.Select(entry => new PurchaseOrderReceiptLine { LineId = entry.Key, Quantity = entry.Value })], actor, cancellationToken);

        return result.Received;
    }

    /// <summary>
    /// Receives units of the order's lines with the serial numbers or lots they came with. Nothing is received when a
    /// receipt handler refuses a line.
    /// </summary>
    /// <param name="order">The purchase order.</param>
    /// <param name="lines">The lines arriving.</param>
    /// <param name="actor">Who receives them.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many units were received, and why the receipt was refused.</returns>
    public async Task<PurchaseOrderReceiptResult> ReceiveAsync(PurchaseOrder order, IReadOnlyList<PurchaseOrderReceiptLine> lines, StockActor actor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);

        if (!order.CanReceive || lines is null)
        {
            return new PurchaseOrderReceiptResult(0, []);
        }

        // Each line arriving is matched to the order's line, and capped at what is still to come.
        var arriving = new List<PurchaseOrderReceiptLine>();

        foreach (var receipt in lines.Where(receipt => receipt is not null && !string.IsNullOrEmpty(receipt.LineId)).GroupBy(receipt => receipt.LineId, StringComparer.Ordinal))
        {
            var line = order.Lines.FirstOrDefault(entry => entry.LineId == receipt.Key);
            var first = receipt.First();
            var quantity = Math.Min(receipt.Sum(entry => Math.Max(0, entry.Quantity)), line?.Outstanding ?? 0);

            if (line is null || quantity <= 0)
            {
                continue;
            }

            arriving.Add(new PurchaseOrderReceiptLine
            {
                LineId = line.LineId,
                Line = line,
                Quantity = quantity,
                SerialNumbers = [.. receipt.SelectMany(entry => entry.SerialNumbers ?? []).Where(serial => !string.IsNullOrWhiteSpace(serial)).Select(serial => serial.Trim())],
                LotNumber = string.IsNullOrWhiteSpace(first.LotNumber) ? null : first.LotNumber.Trim(),
                LotExpiresOn = first.LotExpiresOn,
            });
        }

        if (arriving.Count == 0)
        {
            return new PurchaseOrderReceiptResult(0, []);
        }

        var context = new PurchaseOrderReceiptContext(order, arriving, actor);

        foreach (var handler in _handlers)
        {
            await handler.ReceivingAsync(context, cancellationToken);
        }

        if (context.Errors.Count > 0)
        {
            return new PurchaseOrderReceiptResult(0, context.Errors);
        }

        var received = 0;

        foreach (var receipt in arriving)
        {
            var result = await _inventory.ReceiveAsync(receipt.Line.StockItemId, order.LocationId, receipt.Quantity, order.ItemId, order.Number, actor, cancellationToken);

            // A line whose stock item is gone can't be received; the rest still are.
            if (!result.Succeeded)
            {
                continue;
            }

            receipt.Line.Received += receipt.Quantity;
            receipt.Received = receipt.Quantity;
            received += receipt.Quantity;
        }

        if (received > 0)
        {
            var now = _clock.UtcNow;

            order.Status = order.Lines.All(line => line.Outstanding == 0) ? PurchaseOrderStatus.Received : PurchaseOrderStatus.PartiallyReceived;
            order.ReceivedUtc = order.Status == PurchaseOrderStatus.Received ? now : null;
            order.ModifiedUtc = now;

            await _orders.UpdateAsync(order, cancellationToken);

            foreach (var handler in _handlers)
            {
                await handler.ReceivedAsync(context, cancellationToken);
            }
        }

        return new PurchaseOrderReceiptResult(received, []);
    }
}

/// <summary>
/// What a receipt did.
/// </summary>
/// <param name="Received">How many units were received.</param>
/// <param name="Errors">Why the receipt was refused; nothing was received when there is a reason.</param>
public sealed record PurchaseOrderReceiptResult(int Received, IReadOnlyList<string> Errors)
{
    /// <summary>
    /// Gets whether the receipt was refused.
    /// </summary>
    public bool Refused => Errors.Count > 0;
}
