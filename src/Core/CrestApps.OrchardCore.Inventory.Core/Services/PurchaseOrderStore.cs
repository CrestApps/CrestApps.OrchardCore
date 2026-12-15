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
    /// Gets the newest purchase orders of a supplier account, newest first.
    /// </summary>
    /// <param name="supplierAccountId">The supplier's account.</param>
    /// <param name="take">How many to return at most.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The purchase orders.</returns>
    Task<IReadOnlyList<PurchaseOrder>> ListBySupplierAccountAsync(string supplierAccountId, int take, CancellationToken cancellationToken = default);

    ValueTask CreateAsync(PurchaseOrder order, CancellationToken cancellationToken = default);

    ValueTask UpdateAsync(PurchaseOrder order, CancellationToken cancellationToken = default);

    ValueTask<bool> DeleteAsync(PurchaseOrder order, CancellationToken cancellationToken = default);
}

public sealed class PurchaseOrderQuery
{
    /// <summary>
    /// Gets or sets the start of an order number or a supplier's name to find.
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

    private readonly IEnumerable<IPurchaseOrderObserver> _observers;

    // The status of each order when this store read it, so a save can tell its observers what it was.
    private readonly Dictionary<string, PurchaseOrderStatus> _readStatuses = new(StringComparer.Ordinal);

    public PurchaseOrderStore(ISession session)
        : this(session, [])
    {
    }

    public PurchaseOrderStore(ISession session, IEnumerable<IPurchaseOrderObserver> observers)
        : base(session)
    {
        CollectionName = InventoryConstants.CollectionName;
        _observers = observers ?? [];
    }

    protected override bool CheckConcurrency => true;

    protected override ValueTask LoadingAsync(PurchaseOrder record)
    {
        if (!string.IsNullOrEmpty(record?.ItemId))
        {
            _readStatuses[record.ItemId] = record.Status;
        }

        return ValueTask.CompletedTask;
    }

    protected override async ValueTask CreatedAsync(PurchaseOrder record, CancellationToken cancellationToken)
    {
        _readStatuses[record.ItemId] = record.Status;

        foreach (var observer in _observers)
        {
            await observer.CreatedAsync(record, cancellationToken);
        }
    }

    protected override async ValueTask SavingAsync(PurchaseOrder record)
    {
        // A new order has no document id yet; CreatedAsync tells of it once it is added.
        if (record.Id == 0)
        {
            return;
        }

        PurchaseOrderStatus? previous = _readStatuses.TryGetValue(record.ItemId, out var status) ? status : null;
        _readStatuses[record.ItemId] = record.Status;

        foreach (var observer in _observers)
        {
            await observer.UpdatedAsync(record, previous);
        }
    }

    protected override async ValueTask DeletingAsync(PurchaseOrder model)
    {
        foreach (var observer in _observers)
        {
            await observer.DeletedAsync(model);
        }
    }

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

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim().ToUpperInvariant();

            orders = orders.Where(index => index.Number.StartsWith(search) || index.NormalizedSupplier.StartsWith(search));
        }

        var count = await orders.CountAsync(cancellationToken);
        var page = await orders.OrderByDescending(index => index.CreatedUtc).ThenByDescending(index => index.Id).Skip(skip).Take(take).ListAsync(cancellationToken);

        return (count, page.ToArray());
    }

    public async Task<IReadOnlyList<PurchaseOrder>> ListBySupplierAccountAsync(string supplierAccountId, int take, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(supplierAccountId) || take <= 0)
        {
            return [];
        }

        return [.. await Session.Query<PurchaseOrder, PurchaseOrderIndex>(index => index.SupplierAccountId == supplierAccountId, collection: CollectionName)
            .OrderByDescending(index => index.CreatedUtc)
            .Take(take)
            .ListAsync(cancellationToken)];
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
