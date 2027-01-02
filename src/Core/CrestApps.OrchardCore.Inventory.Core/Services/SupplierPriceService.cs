using CrestApps.OrchardCore.Inventory.Core.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// The default <see cref="ISupplierPriceService"/>: the supplier price lists, read for the suppliers the supplier
/// directory knows.
/// </summary>
public sealed class SupplierPriceService : ISupplierPriceService
{
    private readonly SupplierPriceListStore _lists;
    private readonly ISupplierDirectory _suppliers;
    private readonly IStockItemStore _items;
    private readonly ILocalClock _localClock;

    public SupplierPriceService(SupplierPriceListStore lists, ISupplierDirectory suppliers, IStockItemStore items, ILocalClock localClock)
    {
        _lists = lists;
        _suppliers = suppliers;
        _items = items;
        _localClock = localClock;
    }

    public async Task<SupplierQuote> QuoteAsync(string supplierAccountId, StockItem item, int quantity, string currency, DateOnly? day = null, CancellationToken cancellationToken = default)
    {
        if (item is null || string.IsNullOrWhiteSpace(supplierAccountId) || await _suppliers.FindAsync(supplierAccountId, cancellationToken) is not { } supplier)
        {
            return null;
        }

        var list = await _lists.FindBySupplierAsync(supplier.AccountId, cancellationToken);

        return Quote(supplier, list, item, quantity, currency, day ?? await TodayAsync());
    }

    public async Task<SupplierQuote> FindCheapestAsync(StockItem item, int quantity, string currency, DateOnly? day = null, CancellationToken cancellationToken = default)
    {
        if (item is null)
        {
            return null;
        }

        var today = day ?? await TodayAsync();
        SupplierQuote best = null;

        foreach (var list in await _lists.ListByProductAsync(item.ContentItemId, cancellationToken))
        {
            if (SupplierPricing.Find(list, item.ContentItemId, item.VariantId, quantity, currency, today) is not { } price ||
                await _suppliers.FindAsync(list.SupplierAccountId, cancellationToken) is not { } supplier)
            {
                continue;
            }

            var quote = new SupplierQuote(supplier, price, list.Currency);

            if (best is null || IsBetter(quote, best))
            {
                best = quote;
            }
        }

        return best;
    }

    public async Task<SupplierPricingResult> PriceOrderAsync(PurchaseOrder order, IReadOnlyDictionary<string, (int Ordered, decimal UnitCost)> before = null, CancellationToken cancellationToken = default)
    {
        if (order is not { IsDraft: true } || order.Lines.Count == 0 || string.IsNullOrWhiteSpace(order.SupplierAccountId) ||
            await _suppliers.FindAsync(order.SupplierAccountId, cancellationToken) is not { } supplier)
        {
            return SupplierPricingResult.None;
        }

        var list = await _lists.FindBySupplierAsync(supplier.AccountId, cancellationToken);
        var today = await TodayAsync();

        // A quantity break counts every unit of the item on the order.
        var units = order.Lines
            .Where(line => !string.IsNullOrEmpty(line.StockItemId))
            .GroupBy(line => line.StockItemId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Sum(line => line.Ordered), StringComparer.Ordinal);
        var priced = 0;
        int? leadTime = null;

        foreach (var line in order.Lines)
        {
            var previous = default((int Ordered, decimal UnitCost));
            var isNew = before is null || !before.TryGetValue(line.LineId ?? string.Empty, out previous);

            // A new line keeps a cost given with it; a changed quantity follows the price only while the cost is the
            // price of the old quantity. A cost the buyer typed is kept.
            var look = before is null || (isNew ? line.UnitCost == 0m : previous.Ordered != line.Ordered && previous.UnitCost == line.UnitCost);

            if (!look || string.IsNullOrEmpty(line.StockItemId) || await _items.FindByIdAsync(line.StockItemId, cancellationToken) is not { } item)
            {
                continue;
            }

            var quantity = units.GetValueOrDefault(line.StockItemId, line.Ordered);

            if (!isNew)
            {
                var old = Quote(supplier, list, item, quantity - line.Ordered + previous.Ordered, order.Currency, today);

                if (old.UnitCost != previous.UnitCost)
                {
                    continue;
                }
            }

            var quote = Quote(supplier, list, item, quantity, order.Currency, today);

            if (isNew && quote.LeadTimeDays is { } days)
            {
                leadTime = Math.Max(leadTime ?? 0, days);
            }

            if (quote.UnitCost is { } cost)
            {
                line.UnitCost = cost;
                priced++;
            }
        }

        return new SupplierPricingResult(priced, leadTime);
    }

    public async Task<SupplierQuote> PriceRequisitionLineAsync(PurchaseRequisition requisition, PurchaseRequisitionLine line, StockItem item, CancellationToken cancellationToken = default)
    {
        if (requisition is null || line is null || item is null)
        {
            return null;
        }

        SupplierQuote quote;

        if (string.IsNullOrWhiteSpace(line.SupplierAccountId) && string.IsNullOrWhiteSpace(line.Supplier))
        {
            // Purchasing needs a supplier for each line it orders: the cheapest valid price picks one.
            quote = await FindCheapestAsync(item, line.Quantity, requisition.Currency, cancellationToken: cancellationToken);

            if (quote is not null)
            {
                line.SupplierAccountId = quote.Supplier.AccountId;
                line.Supplier = quote.Supplier.Name;
            }
        }
        else
        {
            quote = await QuoteAsync(line.SupplierAccountId, item, line.Quantity, requisition.Currency, cancellationToken: cancellationToken);
        }

        if (quote?.UnitCost is { } cost)
        {
            line.UnitCost = cost;
        }

        return quote;
    }

    private static SupplierQuote Quote(SupplierInfo supplier, SupplierPriceList list, StockItem item, int quantity, string currency, DateOnly day)
        => new(supplier, SupplierPricing.Find(list, item.ContentItemId, item.VariantId, quantity, currency, day), list?.Currency);

    private static bool IsBetter(SupplierQuote candidate, SupplierQuote best)
    {
        if (candidate.UnitCost != best.UnitCost)
        {
            return candidate.UnitCost < best.UnitCost;
        }

        var candidateDays = candidate.LeadTimeDays ?? int.MaxValue;
        var bestDays = best.LeadTimeDays ?? int.MaxValue;

        return candidateDays != bestDays
            ? candidateDays < bestDays
            : string.Compare(candidate.Supplier.Name, best.Supplier.Name, StringComparison.OrdinalIgnoreCase) < 0;
    }

    private async Task<DateOnly> TodayAsync()
        => DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);
}
