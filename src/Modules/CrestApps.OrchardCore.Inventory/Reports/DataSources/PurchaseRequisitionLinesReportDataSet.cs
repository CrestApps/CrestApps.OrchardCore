using System.Linq.Expressions;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Inventory.Reports.DataSources;

/// <summary>
/// One row per line of a purchase requisition, with its estimated cost, supplier and purchase order. Only purchasing
/// (<see cref="ProcurementPermissions.ManageRequisitions"/>) reads it, since it carries costs.
/// </summary>
public sealed class PurchaseRequisitionLinesReportDataSet : IndexedReportDataSet<PurchaseRequisition, PurchaseRequisitionIndex, ReportChildRow<PurchaseRequisition, PurchaseRequisitionLine>>, IInventoryReportDataSet
{
    /// <summary>
    /// The name of the field that holds the requisition a line belongs to.
    /// </summary>
    public const string RequisitionIdField = "RequisitionId";

    /// <summary>
    /// The name of the field that holds when the requisition was created, the data set's main date.
    /// </summary>
    public const string RequisitionCreatedUtcField = "RequisitionCreatedUtc";

    /// <summary>
    /// Initializes a new instance of the <see cref="PurchaseRequisitionLinesReportDataSet"/> class.
    /// </summary>
    /// <param name="session">The YesSql session requisitions are read from.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public PurchaseRequisitionLinesReportDataSet(
        ISession session,
        IAuthorizationService authorizationService,
        IStringLocalizer<PurchaseRequisitionLinesReportDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(
                InventoryConstants.DataSets.PurchaseRequisitionLines,
                stringLocalizer["Purchase requisition lines"],
                stringLocalizer["One row per stock item a requisition asks for: units, estimated cost, supplier, purchase order, and units in and delivered."]),
            session,
            authorizationService,
            InventoryConstants.CollectionName,
            ProcurementPermissions.ManageRequisitions)
    {
        var S = stringLocalizer;
        var requisition = S["Requisition"].Value;
        var line = S["Line"].Value;

        AddField(RequisitionIdField, S["Requisition ID"], DataFieldType.Text, row => row.Parent.ItemId, requisition)
            .Identifier(InventoryReportDataSource.Own(InventoryConstants.DataSets.PurchaseRequisitions));
        AddField("RequisitionNumber", S["Requisition number"], DataFieldType.Text, row => row.Parent.Number, requisition);
        AddField("RequisitionStatus", S["Requisition status"], DataFieldType.Text, row => row.Parent.Status, requisition);
        AddField(nameof(PurchaseRequisition.Currency), S["Currency"], DataFieldType.Text, row => row.Parent.Currency, requisition);
        AddField(RequisitionCreatedUtcField, S["Requisition asked for"], DataFieldType.DateTime, row => row.Parent.CreatedUtc, requisition);

        AddField(nameof(PurchaseRequisitionLine.LineId), S["Line ID"], DataFieldType.Text, row => row.Child.LineId, line).Identifier();
        AddField(nameof(PurchaseRequisitionLine.StockItemId), S["Stock item ID"], DataFieldType.Text, row => row.Child.StockItemId, line)
            .Identifier(InventoryReportDataSource.Own(CommerceReportDataSets.InventorySource.StockItems));
        AddField(nameof(PurchaseRequisitionLine.Title), S["Item"], DataFieldType.Text, row => row.Child.Title, line);
        AddField(nameof(PurchaseRequisitionLine.Sku), S["SKU"], DataFieldType.Text, row => row.Child.Sku, line);
        AddField(nameof(PurchaseRequisitionLine.Quantity), S["Units asked for"], DataFieldType.Integer, row => row.Child.Quantity, line);
        AddField(nameof(PurchaseRequisitionLine.UnitCost), S["Estimated unit cost"], DataFieldType.Decimal, row => row.Child.UnitCost, line).Description = S["In the requisition's currency."].Value;
        AddField("LineTotal", S["Estimated line cost"], DataFieldType.Decimal, row => row.Child.UnitCost * row.Child.Quantity, line);
        AddField(nameof(PurchaseRequisitionLine.SupplierAccountId), S["Supplier account ID"], DataFieldType.Text, row => row.Child.SupplierAccountId, line)
            .Identifier(new DataFieldReference(CommerceReportDataSets.InventorySource.Name, InventoryConstants.DataSets.Suppliers, SuppliersReportDataSet.AccountIdField));
        AddField(nameof(PurchaseRequisitionLine.Supplier), S["Supplier"], DataFieldType.Text, row => row.Child.Supplier, line);
        AddField(nameof(PurchaseRequisitionLine.PurchaseOrderId), S["Purchase order ID"], DataFieldType.Text, row => row.Child.PurchaseOrderId, line)
            .Identifier(InventoryReportDataSource.Own(CommerceReportDataSets.InventorySource.PurchaseOrders));
        AddField(nameof(PurchaseRequisitionLine.PurchaseOrderNumber), S["Purchase order number"], DataFieldType.Text, row => row.Child.PurchaseOrderNumber, line);
        AddField(nameof(PurchaseRequisitionLine.FromStock), S["Units from stock"], DataFieldType.Integer, row => row.Child.FromStock, line);
        AddField(nameof(PurchaseRequisitionLine.Received), S["Units received"], DataFieldType.Integer, row => row.Child.Received, line);
        AddField(nameof(PurchaseRequisitionLine.Delivered), S["Units delivered"], DataFieldType.Integer, row => row.Child.Delivered, line);

        CompleteDescription();
    }

    /// <inheritdoc/>
    protected override (string Field, Expression<Func<PurchaseRequisitionIndex, DateTime>> Column)? DateColumn
        => (RequisitionCreatedUtcField, index => index.CreatedUtc);

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, Expression<Func<PurchaseRequisitionIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<PurchaseRequisitionIndex, string>>>(StringComparer.Ordinal)
        {
            [RequisitionIdField] = index => index.ItemId,
        };

    /// <inheritdoc/>
    protected override void DescribeColumns(ReportIndexConditions<PurchaseRequisitionIndex> columns)
        => columns
            .Enum("RequisitionStatus", index => index.Status)
            .Text("RequisitionNumber", nameof(PurchaseRequisitionIndex.Number));

    /// <inheritdoc/>
    protected override IEnumerable<ReportChildRow<PurchaseRequisition, PurchaseRequisitionLine>> GetRows(PurchaseRequisition document)
        => ReportChildRow<PurchaseRequisition, PurchaseRequisitionLine>.For(document, document.Lines);
}
