using CrestApps.OrchardCore.Inventory.Core.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Inventory.Core.Indexes;

/// <summary>
/// Indexes purchase requisitions.
/// </summary>
public sealed class PurchaseRequisitionIndexProvider : IndexProvider<PurchaseRequisition>
{
    /// <summary>
    /// The longest title kept in the index.
    /// </summary>
    public const int TitleLength = 255;

    public PurchaseRequisitionIndexProvider()
    {
        CollectionName = InventoryConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<PurchaseRequisition> context)
        => context.For<PurchaseRequisitionIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(requisition => new PurchaseRequisitionIndex
            {
                ItemId = requisition.ItemId,
                Number = requisition.Number,
                NormalizedTitle = StringTruncation.TruncateOrNull(requisition.Title?.Trim().ToUpperInvariant(), TitleLength),
                Status = requisition.Status,
                Demand = requisition.Demand.IsEmpty ? null : requisition.Demand.ToString(),
                AccountId = requisition.AccountId,
                OwnerId = requisition.OwnerId,
                CreatedUtc = requisition.CreatedUtc,
            });
}
