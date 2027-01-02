using System.Linq.Expressions;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Indexes;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Inventory.Reports.DataSources;

/// <summary>
/// One row per serial number or lot: its stock item, location, units received and issued, the purchase order it came on,
/// and the asset it became. Its note is never exposed.
/// </summary>
public sealed class TrackedUnitsReportDataSet : IndexedReportDataSet<TrackedUnit, TrackedUnitIndex>, IInventoryReportDataSet
{
    /// <summary>
    /// The name of the field that holds when the units were received, the data set's main date.
    /// </summary>
    public const string ReceivedUtcField = "ReceivedUtc";

    /// <summary>
    /// Initializes a new instance of the <see cref="TrackedUnitsReportDataSet"/> class.
    /// </summary>
    /// <param name="session">The YesSql session the units are read from.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TrackedUnitsReportDataSet(
        ISession session,
        IAuthorizationService authorizationService,
        IStringLocalizer<TrackedUnitsReportDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(
                InventoryConstants.DataSets.TrackedUnits,
                stringLocalizer["Serial numbers and lots"],
                stringLocalizer["One row per serial number or lot: the stock item, location, units received and issued, the purchase order and the asset it became."]),
            session,
            authorizationService,
            InventoryConstants.CollectionName,
            InventoryPermissions.ViewInventory)
    {
        var S = stringLocalizer;
        var unit = S["Serial number or lot"].Value;

        AddField(CommerceReportDataSets.ItemIdField, S["Unit ID"], DataFieldType.Text, record => record.ItemId, unit).Identifier();
        AddField(nameof(TrackedUnit.StockItemId), S["Stock item ID"], DataFieldType.Text, record => record.StockItemId, unit)
            .Identifier(InventoryReportDataSource.Own(CommerceReportDataSets.InventorySource.StockItems));
        AddField(nameof(TrackedUnit.Title), S["Item"], DataFieldType.Text, record => record.Title, unit);
        AddField(nameof(TrackedUnit.Sku), S["SKU"], DataFieldType.Text, record => record.Sku, unit);
        AddField(nameof(TrackedUnit.Kind), S["Kind"], DataFieldType.Text, record => record.Kind, unit);
        AddField(nameof(TrackedUnit.Number), S["Number"], DataFieldType.Text, record => record.Number, unit);
        AddField(nameof(TrackedUnit.Status), S["Status"], DataFieldType.Text, record => record.Status, unit);
        AddField(nameof(TrackedUnit.LocationId), S["Location ID"], DataFieldType.Text, record => InventoryReportDataSource.LocationOf(record.LocationId), unit)
            .Identifier(InventoryReportDataSource.Own(CommerceReportDataSets.InventorySource.Locations));
        AddField(nameof(TrackedUnit.Quantity), S["Units received"], DataFieldType.Integer, record => record.Quantity, unit);
        AddField(nameof(TrackedUnit.Issued), S["Units issued"], DataFieldType.Integer, record => record.Issued, unit);
        AddField(nameof(TrackedUnit.Remaining), S["Units in stock"], DataFieldType.Integer, record => record.Remaining, unit);
        AddField(nameof(TrackedUnit.ExpiresOn), S["Use by"], DataFieldType.Date, record => record.ExpiresOn, unit);
        AddField(nameof(TrackedUnit.PurchaseOrderId), S["Purchase order ID"], DataFieldType.Text, record => record.PurchaseOrderId, unit)
            .Identifier(InventoryReportDataSource.Own(CommerceReportDataSets.InventorySource.PurchaseOrders));
        AddField(nameof(TrackedUnit.AssetId), S["Asset ID"], DataFieldType.Text, record => record.AssetId, unit).Identifier();
        AddField("LastIssuedTo", S["Last issued to account ID"], DataFieldType.Text, record => record.Issues.Count > 0 ? record.Issues[^1].AccountId : null, unit);
        AddField(ReceivedUtcField, S["Received"], DataFieldType.DateTime, record => record.ReceivedUtc, unit);

        CompleteDescription();
    }

    /// <inheritdoc/>
    protected override (string Field, Expression<Func<TrackedUnitIndex, DateTime>> Column)? DateColumn
        => (ReceivedUtcField, index => index.ReceivedUtc);

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, Expression<Func<TrackedUnitIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<TrackedUnitIndex, string>>>(StringComparer.Ordinal)
        {
            [CommerceReportDataSets.ItemIdField] = index => index.ItemId,
            [nameof(TrackedUnit.StockItemId)] = index => index.StockItemId,
        };

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, string> GetAggregateColumns()
        => new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [CommerceReportDataSets.ItemIdField] = nameof(TrackedUnitIndex.ItemId),
            [nameof(TrackedUnit.StockItemId)] = nameof(TrackedUnitIndex.StockItemId),
            [nameof(TrackedUnit.Kind)] = nameof(TrackedUnitIndex.Kind),
            [nameof(TrackedUnit.Status)] = nameof(TrackedUnitIndex.Status),
            [nameof(TrackedUnit.PurchaseOrderId)] = nameof(TrackedUnitIndex.PurchaseOrderId),
            [ReceivedUtcField] = nameof(TrackedUnitIndex.ReceivedUtc),
        };

    /// <inheritdoc/>
    protected override void DescribeColumns(ReportIndexConditions<TrackedUnitIndex> columns)
        => columns
            .Enum(nameof(TrackedUnit.Status), index => index.Status)
            .Enum(nameof(TrackedUnit.Kind), index => index.Kind);
}
