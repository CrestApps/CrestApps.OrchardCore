using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Stores purchase requisitions, concurrency-checked, in the <c>Inventory</c> collection.
/// </summary>
public sealed class PurchaseRequisitionStore : DocumentCatalog<PurchaseRequisition, PurchaseRequisitionIndex>
{
    public PurchaseRequisitionStore(ISession session)
        : base(session)
    {
        CollectionName = InventoryConstants.CollectionName;
    }

    protected override bool CheckConcurrency => true;

    /// <summary>
    /// Returns a page of the requisitions a scope lets a user see, newest first.
    /// </summary>
    /// <param name="query">What to narrow the page to.</param>
    /// <param name="scope">The scope from <see cref="IPurchaseRequisitionAccessService.ApplyScopeAsync"/>.</param>
    /// <param name="skip">How many to skip.</param>
    /// <param name="take">How many to return.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many match, and the page.</returns>
    public async Task<(int Count, IReadOnlyList<PurchaseRequisition> Items)> PageAsync(PurchaseRequisitionQuery query, PurchaseRequisitionScope scope, int skip, int take, CancellationToken cancellationToken = default)
    {
        if (scope is null)
        {
            return (0, []);
        }

        query ??= new PurchaseRequisitionQuery();

        var requisitions = Session.Query<PurchaseRequisition, PurchaseRequisitionIndex>(PurchaseRequisitionScopeFilter.ToPredicate(scope), collection: CollectionName);

        if (query.Status is { } status)
        {
            requisitions = requisitions.Where(index => index.Status == status);
        }
        else if (!query.All)
        {
            requisitions = requisitions.Where(index => index.Status != PurchaseRequisitionStatus.Delivered && index.Status != PurchaseRequisitionStatus.Canceled);
        }

        if (!string.IsNullOrWhiteSpace(query.Demand))
        {
            var demand = query.Demand.Trim();

            requisitions = requisitions.Where(index => index.Demand == demand);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim().ToUpperInvariant();

            requisitions = requisitions.Where(index => index.Number.StartsWith(search) || index.NormalizedTitle.Contains(search));
        }

        var count = await requisitions.CountAsync(cancellationToken);
        var page = await requisitions.OrderByDescending(index => index.CreatedUtc).ThenByDescending(index => index.Id).Skip(skip).Take(take).ListAsync(cancellationToken);

        return (count, page.ToArray());
    }

    /// <summary>
    /// Lists the requisitions of a status, oldest first.
    /// </summary>
    /// <param name="status">The status.</param>
    /// <param name="take">How many to return at most.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The requisitions.</returns>
    public async Task<IReadOnlyList<PurchaseRequisition>> ListByStatusAsync(PurchaseRequisitionStatus status, int take, CancellationToken cancellationToken = default)
        => [.. await Session.Query<PurchaseRequisition, PurchaseRequisitionIndex>(index => index.Status == status, collection: CollectionName)
            .OrderBy(index => index.CreatedUtc)
            .Take(take)
            .ListAsync(cancellationToken)];
}
