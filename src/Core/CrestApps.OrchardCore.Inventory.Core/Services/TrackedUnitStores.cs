using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// What a page of tracked units is narrowed to.
/// </summary>
public sealed class TrackedUnitQuery
{
    /// <summary>
    /// Gets or sets the start of a serial or lot number to find.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets the status to show, or <see langword="null"/> for every one.
    /// </summary>
    public TrackedUnitStatus? Status { get; set; }

    /// <summary>
    /// Gets or sets the stock item to show the units of, or <see langword="null"/>.
    /// </summary>
    public string StockItemId { get; set; }
}

/// <summary>
/// Stores serial numbers and lots, concurrency-checked, in the <c>Inventory</c> collection.
/// </summary>
public sealed class TrackedUnitStore : DocumentCatalog<TrackedUnit, TrackedUnitIndex>
{
    public TrackedUnitStore(ISession session)
        : base(session)
    {
        CollectionName = InventoryConstants.CollectionName;
    }

    protected override bool CheckConcurrency => true;

    /// <summary>
    /// Finds a stock item's serialized unit by its serial number, whatever its case.
    /// </summary>
    /// <param name="stockItemId">The stock item.</param>
    /// <param name="serialNumber">The serial number.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The unit, or <see langword="null"/>.</returns>
    public async Task<TrackedUnit> FindSerialAsync(string stockItemId, string serialNumber, CancellationToken cancellationToken = default)
    {
        var number = TrackedUnitIndexProvider.Normalize(serialNumber);

        if (string.IsNullOrEmpty(stockItemId) || number is null)
        {
            return null;
        }

        return await Session.Query<TrackedUnit, TrackedUnitIndex>(index => index.StockItemId == stockItemId && index.Kind == StockTracking.Serial && index.NormalizedNumber == number, collection: CollectionName)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// Finds a stock item's lot at a location by its lot number, whatever its case.
    /// </summary>
    /// <param name="stockItemId">The stock item.</param>
    /// <param name="locationId">The location.</param>
    /// <param name="lotNumber">The lot number.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The lot, or <see langword="null"/>.</returns>
    public async Task<TrackedUnit> FindLotAsync(string stockItemId, string locationId, string lotNumber, CancellationToken cancellationToken = default)
    {
        var number = TrackedUnitIndexProvider.Normalize(lotNumber);

        if (string.IsNullOrEmpty(stockItemId) || number is null)
        {
            return null;
        }

        return await Session.Query<TrackedUnit, TrackedUnitIndex>(index => index.StockItemId == stockItemId && index.Kind == StockTracking.Lot && index.LocationId == locationId && index.NormalizedNumber == number, collection: CollectionName)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// Lists a stock item's lots in stock at a location, the oldest received first, so they are issued first in, first
    /// out.
    /// </summary>
    /// <param name="stockItemId">The stock item.</param>
    /// <param name="locationId">The location.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The lots.</returns>
    public async Task<IReadOnlyList<TrackedUnit>> ListLotsInStockAsync(string stockItemId, string locationId, CancellationToken cancellationToken = default)
        => [.. await Session.Query<TrackedUnit, TrackedUnitIndex>(index => index.StockItemId == stockItemId && index.Kind == StockTracking.Lot && index.LocationId == locationId && index.Status == TrackedUnitStatus.InStock, collection: CollectionName)
            .OrderBy(index => index.ReceivedUtc)
            .Take(500)
            .ListAsync(cancellationToken)];

    /// <summary>
    /// Lists a stock item's serialized units in stock, the oldest received first, so they are picked first in, first
    /// out, and searched by the start of their serial number.
    /// </summary>
    /// <param name="stockItemId">The stock item.</param>
    /// <param name="locationIds">The locations to look at, or <see langword="null"/> or empty for every location.</param>
    /// <param name="search">The start of a serial number to find, or <see langword="null"/>.</param>
    /// <param name="take">How many to return at most.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The units.</returns>
    public async Task<IReadOnlyList<TrackedUnit>> ListSerialsInStockAsync(string stockItemId, IReadOnlyCollection<string> locationIds, string search, int take, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(stockItemId) || take <= 0)
        {
            return [];
        }

        var units = Session.Query<TrackedUnit, TrackedUnitIndex>(index => index.StockItemId == stockItemId && index.Kind == StockTracking.Serial && index.Status == TrackedUnitStatus.InStock, collection: CollectionName);

        if (locationIds is { Count: > 0 })
        {
            var locations = locationIds.Select(LocationOf).Distinct(StringComparer.Ordinal).ToArray();

            units = units.Where(index => index.LocationId.IsIn(locations));
        }

        if (TrackedUnitIndexProvider.Normalize(search) is { } prefix)
        {
            units = units.Where(index => index.NormalizedNumber.StartsWith(prefix));
        }

        return [.. await units.OrderBy(index => index.ReceivedUtc).ThenBy(index => index.Id).Take(take).ListAsync(cancellationToken)];
    }

    /// <summary>
    /// Lists the serial numbers and lots last issued for a record, such as an order, that haven't all come back.
    /// </summary>
    /// <param name="issuedFor">The record.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The units, oldest received first.</returns>
    public async Task<IReadOnlyList<TrackedUnit>> ListIssuedForAsync(RecordRef issuedFor, CancellationToken cancellationToken = default)
    {
        if (issuedFor.IsEmpty)
        {
            return [];
        }

        var kind = issuedFor.Kind;
        var id = issuedFor.Id;

        return [.. await Session.Query<TrackedUnit, TrackedUnitIndex>(index => index.IssuedForKind == kind && index.IssuedForId == id, collection: CollectionName)
            .OrderBy(index => index.ReceivedUtc)
            .Take(1000)
            .ListAsync(cancellationToken)];
    }

    private static string LocationOf(string locationId)
        => string.IsNullOrEmpty(locationId) ? InventoryConstants.DefaultLocationId : locationId;

    /// <summary>
    /// Returns a page of tracked units, newest received first.
    /// </summary>
    /// <param name="query">What to narrow the page to.</param>
    /// <param name="skip">How many to skip.</param>
    /// <param name="take">How many to return.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many match, and the page.</returns>
    public async Task<(int Count, IReadOnlyList<TrackedUnit> Items)> PageAsync(TrackedUnitQuery query, int skip, int take, CancellationToken cancellationToken = default)
    {
        query ??= new TrackedUnitQuery();

        var units = Session.Query<TrackedUnit, TrackedUnitIndex>(collection: CollectionName);

        if (query.Status is { } status)
        {
            units = units.Where(index => index.Status == status);
        }

        if (!string.IsNullOrEmpty(query.StockItemId))
        {
            var stockItemId = query.StockItemId;

            units = units.Where(index => index.StockItemId == stockItemId);
        }

        if (TrackedUnitIndexProvider.Normalize(query.Search) is { } search)
        {
            units = units.Where(index => index.NormalizedNumber.StartsWith(search));
        }

        var count = await units.CountAsync(cancellationToken);
        var page = await units.OrderByDescending(index => index.ReceivedUtc).ThenByDescending(index => index.Id).Skip(skip).Take(take).ListAsync(cancellationToken);

        return (count, page.ToArray());
    }
}

/// <summary>
/// Manages tracked units, so their handlers stamp and check them.
/// </summary>
public sealed class TrackedUnitManager : CatalogManager<TrackedUnit>
{
    public TrackedUnitManager(TrackedUnitStore store, IEnumerable<ICatalogEntryHandler<TrackedUnit>> handlers, ILogger<CatalogManager<TrackedUnit>> logger)
        : base(store, handlers, logger)
    {
    }
}

/// <summary>
/// Stamps and checks tracked units: a number, units, and one serial number per stock item.
/// </summary>
internal sealed class TrackedUnitHandler : CatalogEntryHandlerBase<TrackedUnit>
{
    private readonly TrackedUnitStore _store;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    public TrackedUnitHandler(TrackedUnitStore store, IClock clock, IStringLocalizer<TrackedUnitHandler> stringLocalizer)
    {
        _store = store;
        _clock = clock;
        S = stringLocalizer;
    }

    public override Task InitializedAsync(InitializedContext<TrackedUnit> context, CancellationToken cancellationToken = default)
    {
        context.Model.ReceivedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    public override Task InitializingAsync(InitializingContext<TrackedUnit> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);

        return Task.CompletedTask;
    }

    public override Task UpdatingAsync(UpdatingContext<TrackedUnit> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        context.Model.ModifiedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    public override async Task ValidatingAsync(ValidatingContext<TrackedUnit> context, CancellationToken cancellationToken = default)
    {
        var unit = context.Model;

        unit.Number = StringTruncation.TruncateOrNull(unit.Number?.Trim(), SerialNumberText.MaxLength);
        unit.LocationId = string.IsNullOrWhiteSpace(unit.LocationId) ? InventoryConstants.DefaultLocationId : unit.LocationId.Trim();
        unit.Issues ??= [];
        unit.Moves ??= [];

        if (unit.Kind == StockTracking.None)
        {
            context.Result.Fail(new ValidationResult(S["Say whether it is a serial number or a lot."], [nameof(TrackedUnit.Kind)]));
        }

        if (string.IsNullOrEmpty(unit.StockItemId))
        {
            context.Result.Fail(new ValidationResult(S["Choose the stock item."], [nameof(TrackedUnit.StockItemId)]));
        }

        if (unit.Number is null)
        {
            context.Result.Fail(new ValidationResult(S["Enter the serial or lot number."], [nameof(TrackedUnit.Number)]));
        }

        if (unit.Quantity <= 0 || (unit.Kind == StockTracking.Serial && unit.Quantity != 1))
        {
            context.Result.Fail(new ValidationResult(S["A serial number is one unit; a lot has one unit or more."], [nameof(TrackedUnit.Quantity)]));
        }

        if (unit.Issued < 0 || unit.Issued > unit.Quantity)
        {
            context.Result.Fail(new ValidationResult(S["More units were issued than were received."], [nameof(TrackedUnit.Issued)]));
        }

        unit.Status = unit.Issued >= unit.Quantity ? TrackedUnitStatus.Issued : TrackedUnitStatus.InStock;

        if (unit.Kind == StockTracking.Serial && unit.Number is not null &&
            await _store.FindSerialAsync(unit.StockItemId, unit.Number, cancellationToken) is { } other && other.ItemId != unit.ItemId)
        {
            context.Result.Fail(new ValidationResult(S["The serial number {0} of {1} is already recorded.", unit.Number, unit.Title ?? unit.StockItemId], [nameof(TrackedUnit.Number)]));
        }
    }
}
