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
