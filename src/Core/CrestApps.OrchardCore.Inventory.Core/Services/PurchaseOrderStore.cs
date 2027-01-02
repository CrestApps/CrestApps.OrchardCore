using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

public interface IPurchaseOrderStore
{
    ValueTask<PurchaseOrder> FindByIdAsync(string id, CancellationToken cancellationToken = default);

    Task<(int Count, IReadOnlyList<PurchaseOrder> Orders)> PageAsync(PurchaseOrderQuery query, int skip, int take, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the suppliers of recent orders, to suggest when another is started.
    /// </summary>
    Task<IReadOnlyList<string>> ListSuppliersAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists what is on its way from suppliers for some stock items: the units of orders that were placed and have not all
    /// arrived yet.
    /// </summary>
    /// <param name="stockItemIds">The stock items.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>One entry per order and item, the order expected first at the top.</returns>
    Task<IReadOnlyList<IncomingStock>> ListIncomingAsync(IEnumerable<string> stockItemIds, CancellationToken cancellationToken = default);

    ValueTask CreateAsync(PurchaseOrder order, CancellationToken cancellationToken = default);

    ValueTask UpdateAsync(PurchaseOrder order, CancellationToken cancellationToken = default);

    ValueTask<bool> DeleteAsync(PurchaseOrder order, CancellationToken cancellationToken = default);
}

public sealed class PurchaseOrderQuery
{
    /// <summary>
    /// Gets or sets the words to find, in any order: each starts the order's number or the SKU of a line, or is in the
    /// supplier's name or the title of a line.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets the status to show, or <see langword="null"/> for orders not received or canceled yet.
    /// </summary>
    public PurchaseOrderStatus? Status { get; set; }

    public bool All { get; set; }
}

public sealed class PurchaseOrderStore : DocumentCatalog<PurchaseOrder, PurchaseOrderIndex>, IPurchaseOrderStore
{
    private const int SupplierLookback = 200;

    private const int MaxIncomingOrders = 500;

    public PurchaseOrderStore(ISession session)
        : base(session)
    {
        CollectionName = InventoryConstants.CollectionName;
    }

    protected override bool CheckConcurrency => true;

    public async Task<(int Count, IReadOnlyList<PurchaseOrder> Orders)> PageAsync(PurchaseOrderQuery query, int skip, int take, CancellationToken cancellationToken = default)
    {
        query ??= new PurchaseOrderQuery();

        var orders = Session.Query<PurchaseOrder, PurchaseOrderIndex>(collection: CollectionName);

        if (query.Status is { } status)
        {
            orders = orders.Where(index => index.Status == status);
        }
        else if (!query.All)
        {
            orders = orders.Where(index => index.Status != PurchaseOrderStatus.Received && index.Status != PurchaseOrderStatus.Canceled);
        }

        // A SKU can have spaces, so the whole text is looked for at its start too.
        var whole = query.Search?.Trim().ToUpperInvariant();

        foreach (var word in SearchWords.Split(query.Search))
        {
            orders = orders.Where(index =>
                index.Number.StartsWith(word) ||
                index.NormalizedSupplier.Contains(word) ||
                index.ItemId.IsIn<PurchaseOrderLineIndex>(line => line.PurchaseOrderId, line => line.NormalizedSku.StartsWith(whole) || line.NormalizedSku.StartsWith(word) || line.NormalizedTitle.Contains(word)));
        }

        var count = await orders.CountAsync(cancellationToken);
        var page = await orders.OrderByDescending(index => index.CreatedUtc).ThenByDescending(index => index.Id).Skip(skip).Take(take).ListAsync(cancellationToken);

        return (count, page.ToArray());
    }

    public async Task<IReadOnlyList<IncomingStock>> ListIncomingAsync(IEnumerable<string> stockItemIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stockItemIds);

        var wanted = stockItemIds.Where(id => !string.IsNullOrEmpty(id)).ToHashSet(StringComparer.Ordinal);

        if (wanted.Count == 0)
        {
            return [];
        }

        var ids = wanted.ToArray();
        var orders = await Session.Query<PurchaseOrder, PurchaseOrderIndex>(
                index => index.ItemId.IsIn<PurchaseOrderLineIndex>(line => line.PurchaseOrderId, line => line.Incoming > 0 && line.StockItemId.IsIn(ids)),
                collection: CollectionName)
            .OrderByDescending(index => index.CreatedUtc)
            .Take(MaxIncomingOrders)
            .ListAsync(cancellationToken);

        return orders
            .Where(order => order.CanReceive)
            .SelectMany(order => order.Lines
                .Where(line => line.Outstanding > 0 && wanted.Contains(line.StockItemId))
                .GroupBy(line => line.StockItemId, StringComparer.Ordinal)
                .Select(lines => new IncomingStock(lines.Key, lines.Sum(line => line.Outstanding), order.ItemId, order.Number, order.Supplier, order.LocationId, order.ExpectedUtc)))
            .OrderBy(incoming => incoming.ExpectedUtc ?? DateTime.MaxValue)
            .ThenBy(incoming => incoming.Number, StringComparer.Ordinal)
            .ToArray();
    }

    public async Task<IReadOnlyList<string>> ListSuppliersAsync(CancellationToken cancellationToken = default)
        => (await Session.Query<PurchaseOrder, PurchaseOrderIndex>(collection: CollectionName)
                .OrderByDescending(index => index.CreatedUtc)
                .Take(SupplierLookback)
                .ListAsync(cancellationToken))
            .Select(order => order.Supplier?.Trim())
            .Where(supplier => !string.IsNullOrEmpty(supplier))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();
}
