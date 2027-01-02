using System.Linq.Expressions;
using CrestApps.OrchardCore.Assets.Core.Indexes;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Assets.Reports;

/// <summary>
/// One row per asset: its number, name, type, owner, state, life cycle state and warranty end.
/// </summary>
public sealed class AssetRegisterDataSet : IndexedReportDataSet<Asset, AssetIndex>, IAssetsReportDataSet
{
    /// <summary>
    /// The data set's name.
    /// </summary>
    public const string DataSetName = "AssetRegister";

    /// <summary>
    /// The asset id field.
    /// </summary>
    public const string AssetIdField = "AssetId";

    /// <summary>
    /// Initializes a new instance of the <see cref="AssetRegisterDataSet"/> class.
    /// </summary>
    public AssetRegisterDataSet(ISession session, IAuthorizationService authorizationService, IStringLocalizer<AssetRegisterDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["Asset register"], stringLocalizer["One row per asset: its number, name, type, owner, state, life cycle state and warranty end."]),
            session,
            authorizationService,
            AssetsConstants.CollectionName,
            AssetsPermissions.ViewAssets)
    {
        var S = stringLocalizer;
        var group = S["Asset"].Value;

        AddField(AssetIdField, S["Asset ID"], DataFieldType.Text, record => record.ItemId, group).Identifier();
        AddField(nameof(Asset.Number), S["Number"], DataFieldType.Text, record => record.Number, group);
        AddField(nameof(Asset.Name), S["Name"], DataFieldType.Text, record => record.Name, group);
        AddField(nameof(Asset.AssetTypeId), S["Type ID"], DataFieldType.Text, record => record.AssetTypeId, group);
        AddField(nameof(Asset.SerialNumber), S["Serial number"], DataFieldType.Text, record => record.SerialNumber, group);
        AddField(nameof(Asset.OwnerKind), S["Owner kind"], DataFieldType.Text, record => record.OwnerKind.ToString(), group);
        AddField(nameof(Asset.OwnerId), S["Owner ID"], DataFieldType.Text, record => record.OwnerId, group);
        AddField(nameof(Asset.Status), S["State"], DataFieldType.Text, record => record.Status.ToString(), group);
        AddField(nameof(Asset.LifecycleState), S["Life cycle state"], DataFieldType.Text, record => record.LifecycleState?.ToString(), group);
        AddField("WarrantyEnd", S["Warranty ends"], DataFieldType.Date, record => record.Warranty?.EndDate?.ToDateTime(TimeOnly.MinValue), group);
        AddField(nameof(Asset.CreatedUtc), S["Created"], DataFieldType.DateTime, record => record.CreatedUtc, group);

        CompleteDescription();
    }

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, Expression<Func<AssetIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<AssetIndex, string>>>(StringComparer.Ordinal)
        {
            [AssetIdField] = index => index.ItemId,
            [nameof(Asset.AssetTypeId)] = index => index.AssetTypeId,
            [nameof(Asset.OwnerId)] = index => index.OwnerId,
        };

    /// <inheritdoc/>
    protected override void DescribeColumns(ReportIndexConditions<AssetIndex> columns)
    {
        columns.Text(nameof(Asset.Number), nameof(AssetIndex.Number));
        columns.Text(nameof(Asset.Name), nameof(AssetIndex.Name));
        columns.Text(nameof(Asset.Status), nameof(AssetIndex.Status));
        columns.Text(nameof(Asset.LifecycleState), nameof(AssetIndex.LifecycleState));
    }
}
