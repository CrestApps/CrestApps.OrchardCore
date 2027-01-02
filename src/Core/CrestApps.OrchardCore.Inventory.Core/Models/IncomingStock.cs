namespace CrestApps.OrchardCore.Inventory.Core.Models;

/// <summary>
/// Units of a stock item that are on their way from a supplier.
/// </summary>
/// <param name="StockItemId">The stock item.</param>
/// <param name="Quantity">The units still to come.</param>
/// <param name="PurchaseOrderId">The purchase order they are on.</param>
/// <param name="Number">The purchase order's number.</param>
/// <param name="Supplier">Who they come from.</param>
/// <param name="LocationId">The stock location they arrive at.</param>
/// <param name="ExpectedUtc">The day they are expected, at noon UTC, or <see langword="null"/> when nobody said.</param>
public sealed record IncomingStock(
    string StockItemId,
    int Quantity,
    string PurchaseOrderId,
    string Number,
    string Supplier,
    string LocationId,
    DateTime? ExpectedUtc);
