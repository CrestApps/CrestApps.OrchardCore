using CrestApps.OrchardCore.Inventory.Core.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Inventory.Core.Indexes;

/// <summary>
/// Maps the lines of a purchase order to <see cref="PurchaseOrderLineIndex"/>.
/// </summary>
public sealed class PurchaseOrderLineIndexProvider : IndexProvider<PurchaseOrder>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PurchaseOrderLineIndexProvider"/> class.
    /// </summary>
    public PurchaseOrderLineIndexProvider()
    {
        CollectionName = InventoryConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<PurchaseOrder> context)
    {
        context.For<PurchaseOrderLineIndex>()
            .ExclusiveToDocumentType()
            .Map(order => order.Lines.Select(line => new PurchaseOrderLineIndex
            {
                PurchaseOrderId = order.ItemId,
                StockItemId = line.StockItemId,
                NormalizedSku = StockItemIndexProvider.Normalize(line.Sku),
                NormalizedTitle = StockItemIndexProvider.Normalize(line.Title),
                Incoming = order.CanReceive ? line.Outstanding : 0,
            }));
    }
}
