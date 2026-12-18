using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Inventory.Core.Indexes;

/// <summary>
/// One row per serial number or lot, to find a stock item's units by number and list them.
/// </summary>
public sealed class TrackedUnitIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the stock item.
    /// </summary>
    public string StockItemId { get; set; }

    /// <summary>
    /// Gets or sets whether a serial number or a lot.
    /// </summary>
    public StockTracking Kind { get; set; }

    /// <summary>
    /// Gets or sets the number in upper case, so a number is found whatever its case.
    /// </summary>
    public string NormalizedNumber { get; set; }

    /// <summary>
    /// Gets or sets where they stand.
    /// </summary>
    public TrackedUnitStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the location.
    /// </summary>
    public string LocationId { get; set; }

    /// <summary>
    /// Gets or sets the purchase order they were received for.
    /// </summary>
    public string PurchaseOrderId { get; set; }

    /// <summary>
    /// Gets or sets when they were received.
    /// </summary>
    public DateTime ReceivedUtc { get; set; }

    /// <summary>
    /// Gets or sets the kind of record they were last issued for, such as an order, or <see langword="null"/>.
    /// </summary>
    public string IssuedForKind { get; set; }

    /// <summary>
    /// Gets or sets the record they were last issued for, or <see langword="null"/>.
    /// </summary>
    public string IssuedForId { get; set; }
}

/// <summary>
/// Indexes tracked units.
/// </summary>
public sealed class TrackedUnitIndexProvider : IndexProvider<TrackedUnit>
{
    public TrackedUnitIndexProvider()
    {
        CollectionName = InventoryConstants.CollectionName;
    }

    /// <summary>
    /// Puts a serial or lot number in the one form the index keeps.
    /// </summary>
    /// <param name="number">The number.</param>
    /// <returns>The number trimmed and in upper case.</returns>
    public static string Normalize(string number)
        => string.IsNullOrWhiteSpace(number) ? null : number.Trim().ToUpperInvariant();

    /// <inheritdoc/>
    public override void Describe(DescribeContext<TrackedUnit> context)
        => context.For<TrackedUnitIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(unit => new TrackedUnitIndex
            {
                ItemId = unit.ItemId,
                StockItemId = unit.StockItemId,
                Kind = unit.Kind,
                NormalizedNumber = Normalize(unit.Number),
                Status = unit.Status,
                LocationId = unit.LocationId,
                PurchaseOrderId = unit.PurchaseOrderId,
                ReceivedUtc = unit.ReceivedUtc,
                IssuedForKind = LastIssue(unit)?.IssuedFor.Kind,
                IssuedForId = LastIssue(unit)?.IssuedFor.Id,
            });

    private static TrackedUnitIssue LastIssue(TrackedUnit unit)
        => unit.Issues is { Count: > 0 } issues && !issues[^1].IssuedFor.IsEmpty ? issues[^1] : null;
}
