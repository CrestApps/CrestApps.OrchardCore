using System.ComponentModel.DataAnnotations;
using CrestApps.Core;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Numbering;
using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// What a page of purchase requisitions is narrowed to.
/// </summary>
public sealed class PurchaseRequisitionQuery
{
    /// <summary>
    /// Gets or sets the start of a number or a title to find.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets the status to show, or <see langword="null"/> for the open ones (neither delivered nor canceled).
    /// </summary>
    public PurchaseRequisitionStatus? Status { get; set; }

    /// <summary>
    /// Gets or sets whether every status is shown.
    /// </summary>
    public bool All { get; set; }

    /// <summary>
    /// Gets or sets the demand to show the requisitions of, as <c>Kind:Id</c>, or <see langword="null"/>.
    /// </summary>
    public string Demand { get; set; }
}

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

    /// <summary>
    /// Lists the requisitions of a demand.
    /// </summary>
    /// <param name="demand">The demand, as <c>Kind:Id</c>.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The requisitions.</returns>
    public async Task<IReadOnlyList<PurchaseRequisition>> ListByDemandAsync(string demand, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(demand)
            ? []
            : [.. await Session.Query<PurchaseRequisition, PurchaseRequisitionIndex>(index => index.Demand == demand, collection: CollectionName).ListAsync(cancellationToken)];
}

/// <summary>
/// Manages purchase requisitions, so their handlers number, stamp and check them.
/// </summary>
public sealed class PurchaseRequisitionManager : CatalogManager<PurchaseRequisition>
{
    public PurchaseRequisitionManager(PurchaseRequisitionStore store, IEnumerable<ICatalogEntryHandler<PurchaseRequisition>> handlers, ILogger<CatalogManager<PurchaseRequisition>> logger)
        : base(store, handlers, logger)
    {
    }
}

/// <summary>
/// Numbers, stamps and checks purchase requisitions.
/// </summary>
internal sealed class PurchaseRequisitionHandler : CatalogEntryHandlerBase<PurchaseRequisition>
{
    /// <summary>
    /// The most lines a requisition holds.
    /// </summary>
    public const int MaxLines = 200;

    private readonly INumberSeries _numberSeries;
    private readonly IStockItemStore _items;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    public PurchaseRequisitionHandler(INumberSeries numberSeries, IStockItemStore items, IClock clock, IStringLocalizer<PurchaseRequisitionHandler> stringLocalizer)
    {
        _numberSeries = numberSeries;
        _items = items;
        _clock = clock;
        S = stringLocalizer;
    }

    public override Task InitializedAsync(InitializedContext<PurchaseRequisition> context, CancellationToken cancellationToken = default)
    {
        context.Model.CreatedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    public override async Task CreatingAsync(CreatingContext<PurchaseRequisition> context, CancellationToken cancellationToken = default)
    {
        if (context.Model.CreatedUtc == default)
        {
            context.Model.CreatedUtc = _clock.UtcNow;
        }

        // Every line has an id, even one created without being checked first, so purchase order lines can name it.
        foreach (var line in context.Model.Lines ?? [])
        {
            line.LineId = string.IsNullOrWhiteSpace(line.LineId) ? UniqueId.GenerateId() : line.LineId;
        }

        if (string.IsNullOrWhiteSpace(context.Model.Number))
        {
            context.Model.Number = (await _numberSeries.NextAsync(InventoryConstants.RequisitionNumberSeries, null, cancellationToken)).Text;
        }
    }

    public override Task InitializingAsync(InitializingContext<PurchaseRequisition> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);

        return Task.CompletedTask;
    }

    public override Task UpdatingAsync(UpdatingContext<PurchaseRequisition> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        context.Model.ModifiedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    public override async Task ValidatingAsync(ValidatingContext<PurchaseRequisition> context, CancellationToken cancellationToken = default)
    {
        var requisition = context.Model;

        requisition.Title = StringTruncation.TruncateOrNull(requisition.Title?.Trim(), PurchaseRequisitionIndexProvider.TitleLength);
        requisition.Currency = string.IsNullOrWhiteSpace(requisition.Currency) ? null : requisition.Currency.Trim().ToUpperInvariant();
        requisition.LocationId = string.IsNullOrWhiteSpace(requisition.LocationId) ? InventoryConstants.DefaultLocationId : requisition.LocationId.Trim();
        requisition.Lines ??= [];

        if (string.IsNullOrWhiteSpace(requisition.Title))
        {
            context.Result.Fail(new ValidationResult(S["Say what the stock is for."], [nameof(PurchaseRequisition.Title)]));
        }

        if (requisition.Lines.Count > MaxLines)
        {
            context.Result.Fail(new ValidationResult(S["A requisition holds at most {0} lines.", MaxLines], [nameof(PurchaseRequisition.Lines)]));
        }

        foreach (var line in requisition.Lines)
        {
            line.LineId = string.IsNullOrWhiteSpace(line.LineId) ? UniqueId.GenerateId() : line.LineId.Trim();

            if (line.Quantity <= 0)
            {
                context.Result.Fail(new ValidationResult(S["Enter how many of {0} to buy, or remove it.", line.Title ?? line.StockItemId], [nameof(PurchaseRequisition.Lines)]));
            }

            if (line.UnitCost < 0)
            {
                context.Result.Fail(new ValidationResult(S["A cost can't be negative."], [nameof(PurchaseRequisition.Lines)]));
            }

            if (string.IsNullOrEmpty(line.StockItemId) || await _items.FindByIdAsync(line.StockItemId, cancellationToken) is not { } item)
            {
                context.Result.Fail(new ValidationResult(S["The item {0} isn't counted in stock.", line.Title ?? line.StockItemId ?? string.Empty], [nameof(PurchaseRequisition.Lines)]));

                continue;
            }

            line.Title ??= item.Title;
            line.Sku ??= item.Sku;
        }

        if (requisition.Lines.Select(line => line.LineId).Distinct(StringComparer.Ordinal).Count() != requisition.Lines.Count)
        {
            context.Result.Fail(new ValidationResult(S["Two lines have the same id."], [nameof(PurchaseRequisition.Lines)]));
        }
    }
}
