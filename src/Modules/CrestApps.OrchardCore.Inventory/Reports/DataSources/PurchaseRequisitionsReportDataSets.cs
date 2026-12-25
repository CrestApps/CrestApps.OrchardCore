using System.Linq.Expressions;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Inventory.Reports.DataSources;

/// <summary>
/// One row per purchase requisition the reader may see (the requisition scope: every one for purchasing, one's own
/// otherwise): its number, title, demand, customer, status, units and dates. Costs are in the lines data set, which
/// only purchasing reads.
/// </summary>
public sealed class PurchaseRequisitionsReportDataSet : IndexedReportDataSet<PurchaseRequisition, PurchaseRequisitionIndex>, IInventoryReportDataSet
{
    /// <summary>
    /// The name of the field that holds when the requisition was created, the data set's main date.
    /// </summary>
    public const string CreatedUtcField = "CreatedUtc";

    private readonly IPurchaseRequisitionAccessService _access;

    /// <summary>
    /// Initializes a new instance of the <see cref="PurchaseRequisitionsReportDataSet"/> class.
    /// </summary>
    /// <param name="session">The YesSql session requisitions are read from.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="access">The requisition access rule.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public PurchaseRequisitionsReportDataSet(
        ISession session,
        IAuthorizationService authorizationService,
        IPurchaseRequisitionAccessService access,
        IStringLocalizer<PurchaseRequisitionsReportDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(
                InventoryConstants.DataSets.PurchaseRequisitions,
                stringLocalizer["Purchase requisitions"],
                stringLocalizer["One row per request to buy stock: its number, title, demand, customer, status, units and dates."]),
            session,
            authorizationService,
            InventoryConstants.CollectionName,
            ProcurementPermissions.RequestPurchases)
    {
        _access = access;

        var S = stringLocalizer;
        var requisition = S["Requisition"].Value;
        var units = S["Units"].Value;
        var dates = S["Dates"].Value;

        AddField(CommerceReportDataSets.ItemIdField, S["Requisition ID"], DataFieldType.Text, record => record.ItemId, requisition).Identifier();
        AddField(nameof(PurchaseRequisition.Number), S["Requisition number"], DataFieldType.Text, record => record.Number, requisition);
        AddField(nameof(PurchaseRequisition.Title), S["For"], DataFieldType.Text, record => record.Title, requisition);
        AddField(nameof(PurchaseRequisition.Status), S["Status"], DataFieldType.Text, record => record.Status, requisition);
        AddField(nameof(PurchaseRequisition.Demand), S["Demand"], DataFieldType.Text, record => record.Demand.IsEmpty ? null : record.Demand.ToString(), requisition);
        AddField(nameof(PurchaseRequisition.AccountId), S["Customer account ID"], DataFieldType.Text, record => record.AccountId, requisition).Identifier();
        AddField(nameof(PurchaseRequisition.LocationId), S["Location ID"], DataFieldType.Text, record => record.LocationId, requisition)
            .Identifier(InventoryReportDataSource.Own(CommerceReportDataSets.InventorySource.Locations));
        AddField(nameof(PurchaseRequisition.OwnerId), S["Asked for by user ID"], DataFieldType.Text, record => record.OwnerId, requisition).Identifier(ReportDataReferences.User());
        AddField(nameof(PurchaseRequisition.Author), S["Asked for by"], DataFieldType.Text, record => record.Author, requisition);

        AddField("LineCount", S["Lines"], DataFieldType.Integer, record => record.Lines?.Count ?? 0, units);
        AddField("Units", S["Units asked for"], DataFieldType.Integer, record => record.Lines?.Sum(line => line.Quantity) ?? 0, units);
        AddField("UnitsIn", S["Units in"], DataFieldType.Integer, record => record.Lines?.Sum(line => Math.Min(line.Quantity, line.FromStock + line.Received)) ?? 0, units);
        AddField("UnitsDelivered", S["Units delivered"], DataFieldType.Integer, record => record.Lines?.Sum(line => line.Delivered) ?? 0, units);

        AddField(CreatedUtcField, S["Asked for"], DataFieldType.DateTime, record => record.CreatedUtc, dates);
        AddField(nameof(PurchaseRequisition.SubmittedUtc), S["Submitted"], DataFieldType.DateTime, record => record.SubmittedUtc, dates);
        AddField(nameof(PurchaseRequisition.DeliveredUtc), S["Delivered"], DataFieldType.DateTime, record => record.DeliveredUtc, dates);
        AddField(nameof(PurchaseRequisition.NeededBy), S["Needed by"], DataFieldType.Date, record => record.NeededBy, dates);

        CompleteDescription();
    }

    /// <inheritdoc/>
    protected override (string Field, Expression<Func<PurchaseRequisitionIndex, DateTime>> Column)? DateColumn
        => (CreatedUtcField, index => index.CreatedUtc);

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, Expression<Func<PurchaseRequisitionIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<PurchaseRequisitionIndex, string>>>(StringComparer.Ordinal)
        {
            [CommerceReportDataSets.ItemIdField] = index => index.ItemId,
            [nameof(PurchaseRequisition.AccountId)] = index => index.AccountId,
        };

    /// <inheritdoc/>
    protected override bool CanAggregate => false;

    /// <inheritdoc/>
    protected override void DescribeColumns(ReportIndexConditions<PurchaseRequisitionIndex> columns)
        => columns
            .Enum(nameof(PurchaseRequisition.Status), index => index.Status)
            .Text(nameof(PurchaseRequisition.Number), nameof(PurchaseRequisitionIndex.Number));

    /// <inheritdoc/>
    protected override Task<Func<IQueryIndex<PurchaseRequisitionIndex>, IQueryIndex<PurchaseRequisitionIndex>>> RestrictAsync(DataSourceContext context, CancellationToken cancellationToken)
        => PurchaseRequisitionReportScope.RestrictAsync(_access, context);
}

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

/// <summary>
/// Applies the requisition scope to a data set's read.
/// </summary>
internal static class PurchaseRequisitionReportScope
{
    public static async Task<Func<IQueryIndex<PurchaseRequisitionIndex>, IQueryIndex<PurchaseRequisitionIndex>>> RestrictAsync(IPurchaseRequisitionAccessService access, DataSourceContext context)
    {
        if (await access.ApplyScopeAsync(context?.User) is not { } scope)
        {
            return null;
        }

        var predicate = PurchaseRequisitionScopeFilter.ToPredicate(scope);

        return rows => rows.Where(predicate);
    }
}
