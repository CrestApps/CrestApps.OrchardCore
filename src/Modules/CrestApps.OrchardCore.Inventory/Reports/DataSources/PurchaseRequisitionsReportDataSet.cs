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
