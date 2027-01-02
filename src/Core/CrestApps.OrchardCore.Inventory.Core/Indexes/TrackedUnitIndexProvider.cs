using CrestApps.OrchardCore.Inventory.Core.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Inventory.Core.Indexes;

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
