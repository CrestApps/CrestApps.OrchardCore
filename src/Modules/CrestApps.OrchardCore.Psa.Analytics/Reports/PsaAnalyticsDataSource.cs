using CrestApps.OrchardCore.Psa.Analytics.Indexes;
using CrestApps.OrchardCore.Psa.Analytics.Models;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using OrchardCore.Security.Permissions;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Psa.Analytics.Reports;

/// <summary>
/// A data set of the PSA analytics data source.
/// </summary>
public interface IPsaAnalyticsReportDataSet : IRecordDataSet
{
}

/// <summary>
/// The PSA analytics data source, for reports and data pipelines: the nightly KPI snapshots, for the trends. The
/// service and delivery KPIs and the financial KPIs are separate data sets, so money is only read with
/// <see cref="PsaAnalyticsPermissions.ViewPsaFinancials"/>. A snapshot is computed over every record of the site, so
/// both also need <see cref="PsaAnalyticsPermissions.ViewSiteWidePsaTrends"/>.
/// </summary>
public sealed class PsaAnalyticsReportDataSource : RecordDataSource, IDataSource
{
    private readonly IPsaAnalyticsReportDataSet[] _dataSets;

    /// <summary>
    /// Initializes a new instance of the <see cref="PsaAnalyticsReportDataSource"/> class.
    /// </summary>
    /// <param name="dataSets">The data sets.</param>
    public PsaAnalyticsReportDataSource(IEnumerable<IPsaAnalyticsReportDataSet> dataSets)
    {
        _dataSets = dataSets.ToArray();
    }

    /// <summary>Gets the name of the data source.</summary>
    public static string Name => "PsaAnalytics";

    /// <summary>Gets the name people see.</summary>
    public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<PsaAnalyticsReportDataSource>("PSA analytics");

    /// <summary>Gets what the data source holds.</summary>
    public static LocalizationSource Description { get; } = LocalizationSource.Create<PsaAnalyticsReportDataSource>("The PSA KPIs kept every night for the whole site: one row per day with the month to date up to that day.");

    /// <inheritdoc/>
    protected override IEnumerable<IRecordDataSet> DataSets => _dataSets;
}

/// <summary>
/// One row per KPI snapshot, with the KPIs of one group.
/// </summary>
public abstract class PsaKpiSnapshotDataSet : IndexedReportDataSet<PsaKpiSnapshot, PsaKpiSnapshotIndex>, IPsaAnalyticsReportDataSet
{
    private protected PsaKpiSnapshotDataSet(
        DataSetDescriptor descriptor,
        ISession session,
        IAuthorizationService authorizationService,
        IStringLocalizer stringLocalizer,
        IReadOnlyList<(string Name, LocalizedString Label)> kpis,
        Permission permission)
        : base(descriptor, session, authorizationService, PsaAnalyticsConstants.CollectionName, permission, PsaAnalyticsPermissions.ViewSiteWidePsaTrends)
    {
        var S = stringLocalizer;
        var snapshot = S["Snapshot"].Value;
        var values = S["KPIs"].Value;

        AddField("SnapshotId", S["Snapshot ID"], DataFieldType.Text, row => row.ItemId, snapshot).Identifier();
        AddField(nameof(PsaKpiSnapshot.Date), S["Day"], DataFieldType.Date, row => row.Date.ToDateTime(TimeOnly.MinValue), snapshot);
        AddField(nameof(PsaKpiSnapshot.PeriodStart), S["Period first day"], DataFieldType.Date, row => row.PeriodStart.ToDateTime(TimeOnly.MinValue), snapshot);

        foreach (var (name, label) in kpis)
        {
            AddField(name, label, DataFieldType.Decimal, row => row.Values.GetValueOrDefault(name), values);
        }

        CompleteDescription();
    }

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, System.Linq.Expressions.Expression<Func<PsaKpiSnapshotIndex, string>>> KeyColumns =>
        new Dictionary<string, System.Linq.Expressions.Expression<Func<PsaKpiSnapshotIndex, string>>>(StringComparer.Ordinal)
        {
            ["SnapshotId"] = index => index.ItemId,
        };
}

/// <summary>
/// The service and delivery KPIs of each snapshot, read only with <see cref="PsaAnalyticsPermissions.ViewPsaAnalytics"/>
/// and <see cref="PsaAnalyticsPermissions.ViewSiteWidePsaTrends"/>.
/// </summary>
public sealed class PsaKpiSnapshotsDataSet : PsaKpiSnapshotDataSet
{
    /// <summary>The name of the data set.</summary>
    public const string DataSetName = "KpiSnapshots";

    /// <summary>
    /// Initializes a new instance of the <see cref="PsaKpiSnapshotsDataSet"/> class.
    /// </summary>
    public PsaKpiSnapshotsDataSet(ISession session, IAuthorizationService authorizationService, IStringLocalizer<PsaKpiSnapshotsDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["PSA KPI snapshots"], stringLocalizer["One row per day: the service and delivery KPIs of the month to date up to that day, for the whole site."]),
            session,
            authorizationService,
            stringLocalizer,
            [
                (PsaKpiNames.UtilizationPercent, stringLocalizer["Utilization %"]),
                (PsaKpiNames.SlaAttainmentPercent, stringLocalizer["Service level attainment %"]),
                (PsaKpiNames.FirstResponseMedianMinutes, stringLocalizer["Median first response (minutes)"]),
                (PsaKpiNames.ResolutionMedianMinutes, stringLocalizer["Median resolution (minutes)"]),
                (PsaKpiNames.FirstContactResolutionPercent, stringLocalizer["First contact resolution %"]),
                (PsaKpiNames.CsatAverage, stringLocalizer["Average CSAT"]),
                (PsaKpiNames.ReopenPercent, stringLocalizer["Reopen rate %"]),
                (PsaKpiNames.OpenTickets, stringLocalizer["Open tickets"]),
                (PsaKpiNames.TimeApprovalCompliancePercent, stringLocalizer["Time approval compliance %"]),
                (PsaKpiNames.ChangeSuccessPercent, stringLocalizer["Change success rate %"]),
            ],
            PsaAnalyticsPermissions.ViewPsaAnalytics)
    {
    }
}

/// <summary>
/// The financial KPIs of each snapshot, read only with <see cref="PsaAnalyticsPermissions.ViewPsaFinancials"/> and
/// <see cref="PsaAnalyticsPermissions.ViewSiteWidePsaTrends"/>.
/// </summary>
public sealed class PsaFinancialKpiSnapshotsDataSet : PsaKpiSnapshotDataSet
{
    /// <summary>The name of the data set.</summary>
    public const string DataSetName = "FinancialKpiSnapshots";

    /// <summary>
    /// Initializes a new instance of the <see cref="PsaFinancialKpiSnapshotsDataSet"/> class.
    /// </summary>
    public PsaFinancialKpiSnapshotsDataSet(ISession session, IAuthorizationService authorizationService, IStringLocalizer<PsaFinancialKpiSnapshotsDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["PSA financial KPI snapshots"], stringLocalizer["One row per day: the financial KPIs of the month to date up to that day, for the whole site."]),
            session,
            authorizationService,
            stringLocalizer,
            [
                (PsaKpiNames.RealizationPercent, stringLocalizer["Realization %"]),
                (PsaKpiNames.Mrr, stringLocalizer["MRR"]),
                (PsaKpiNames.Arr, stringLocalizer["ARR"]),
                (PsaKpiNames.ChurnPercent, stringLocalizer["Churn %"]),
                (PsaKpiNames.UnbilledWip, stringLocalizer["Unbilled work"]),
                (PsaKpiNames.Receivables, stringLocalizer["Receivables"]),
                (PsaKpiNames.Dso, stringLocalizer["DSO (days)"]),
            ],
            PsaAnalyticsPermissions.ViewPsaFinancials)
    {
    }
}
