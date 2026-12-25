using System.Linq.Expressions;
using CrestApps.OrchardCore.Assets.Core.Indexes;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Assets.Reports;

/// <summary>
/// A data set of the Assets data source.
/// </summary>
public interface IAssetsReportDataSet : IRecordDataSet
{
}

/// <summary>
/// The Assets data source, for reports and data pipelines: the configuration items and the software licenses. It needs
/// the permission to view assets.
/// </summary>
public sealed class AssetsReportDataSource : RecordDataSource, IDataSource
{
    private readonly IAssetsReportDataSet[] _dataSets;

    /// <summary>
    /// Initializes a new instance of the <see cref="AssetsReportDataSource"/> class.
    /// </summary>
    /// <param name="dataSets">The data sets.</param>
    public AssetsReportDataSource(IEnumerable<IAssetsReportDataSet> dataSets)
    {
        _dataSets = dataSets.ToArray();
    }

    /// <summary>
    /// Gets the name of the data source.
    /// </summary>
    public static string Name => "Assets";

    /// <summary>
    /// Gets the name people see.
    /// </summary>
    public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<AssetsReportDataSource>("Assets");

    /// <summary>
    /// Gets what the data source holds.
    /// </summary>
    public static LocalizationSource Description { get; } = LocalizationSource.Create<AssetsReportDataSource>("The assets kept as configuration items and the software licenses installed on them.");

    /// <inheritdoc/>
    protected override IEnumerable<IRecordDataSet> DataSets => _dataSets;
}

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

/// <summary>
/// One row per software license: its product, seats and how many are used, expiry and account.
/// </summary>
public sealed class SoftwareLicensesDataSet : IndexedReportDataSet<SoftwareLicense, SoftwareLicenseIndex>, IAssetsReportDataSet
{
    /// <summary>
    /// The data set's name.
    /// </summary>
    public const string DataSetName = "SoftwareLicenses";

    /// <summary>
    /// The license id field.
    /// </summary>
    public const string LicenseIdField = "LicenseId";

    /// <summary>
    /// Initializes a new instance of the <see cref="SoftwareLicensesDataSet"/> class.
    /// </summary>
    public SoftwareLicensesDataSet(ISession session, IAuthorizationService authorizationService, IStringLocalizer<SoftwareLicensesDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["Software licenses"], stringLocalizer["One row per software license: its product, seats and how many are used, expiry and account."]),
            session,
            authorizationService,
            AssetsConstants.CollectionName,
            AssetsPermissions.ViewAssets)
    {
        var S = stringLocalizer;
        var group = S["Software license"].Value;

        AddField(LicenseIdField, S["License ID"], DataFieldType.Text, record => record.ItemId, group).Identifier();
        AddField(nameof(SoftwareLicense.Number), S["Number"], DataFieldType.Text, record => record.Number, group);
        AddField(nameof(SoftwareLicense.Product), S["Product"], DataFieldType.Text, record => record.Product, group);
        AddField(nameof(SoftwareLicense.Version), S["Version"], DataFieldType.Text, record => record.Version, group);
        AddField(nameof(SoftwareLicense.Publisher), S["Publisher"], DataFieldType.Text, record => record.Publisher, group);
        AddField(nameof(SoftwareLicense.Seats), S["Seats"], DataFieldType.Integer, record => record.Seats, group);
        AddField("SeatsUsed", S["Seats used"], DataFieldType.Integer, record => record.AssetIds?.Count ?? 0, group);
        AddField(nameof(SoftwareLicense.ExpiresOn), S["Valid until"], DataFieldType.Date, record => record.ExpiresOn?.ToDateTime(TimeOnly.MinValue), group);
        AddField(nameof(SoftwareLicense.AccountId), S["Account ID"], DataFieldType.Text, record => record.AccountId, group);
        AddField(nameof(SoftwareLicense.CreatedUtc), S["Created"], DataFieldType.DateTime, record => record.CreatedUtc, group);

        CompleteDescription();
    }

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, Expression<Func<SoftwareLicenseIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<SoftwareLicenseIndex, string>>>(StringComparer.Ordinal)
        {
            [LicenseIdField] = index => index.ItemId,
            [nameof(SoftwareLicense.AccountId)] = index => index.AccountId,
        };

    /// <inheritdoc/>
    protected override void DescribeColumns(ReportIndexConditions<SoftwareLicenseIndex> columns)
    {
        columns.Text(nameof(SoftwareLicense.Number), nameof(SoftwareLicenseIndex.Number));
        columns.Text(nameof(SoftwareLicense.Product), nameof(SoftwareLicenseIndex.Product));
    }
}
