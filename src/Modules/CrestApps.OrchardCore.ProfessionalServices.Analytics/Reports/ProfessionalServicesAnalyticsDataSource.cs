using CrestApps.OrchardCore.ProfessionalServices.Analytics.Indexes;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Models;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using OrchardCore.Security.Permissions;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Reports;

/// <summary>
/// A data set of the professional services analytics data source.
/// </summary>
public interface IProfessionalServicesAnalyticsReportDataSet : IRecordDataSet
{
}

/// <summary>
/// The professional services analytics data source, for reports and data pipelines: the nightly KPI snapshots, for the trends. The
/// service and delivery KPIs and the financial KPIs are separate data sets, so money is only read with
/// <see cref="ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesFinancials"/>. A snapshot is computed over every record of the site, so
/// both also need <see cref="ProfessionalServicesAnalyticsPermissions.ViewSiteWideProfessionalServicesTrends"/>.
/// </summary>
public sealed class ProfessionalServicesAnalyticsReportDataSource : RecordDataSource, IDataSource
{
    private readonly IProfessionalServicesAnalyticsReportDataSet[] _dataSets;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProfessionalServicesAnalyticsReportDataSource"/> class.
    /// </summary>
    /// <param name="dataSets">The data sets.</param>
    public ProfessionalServicesAnalyticsReportDataSource(IEnumerable<IProfessionalServicesAnalyticsReportDataSet> dataSets)
    {
        _dataSets = dataSets.ToArray();
    }

    /// <summary>Gets the name of the data source.</summary>
    public static string Name => "ProfessionalServicesAnalytics";

    /// <summary>Gets the name people see.</summary>
    public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<ProfessionalServicesAnalyticsReportDataSource>("Professional services analytics");

    /// <summary>Gets what the data source holds.</summary>
    public static LocalizationSource Description { get; } = LocalizationSource.Create<ProfessionalServicesAnalyticsReportDataSource>("The professional services KPIs kept every night for the whole site: one row per day with the month to date up to that day.");

    /// <inheritdoc/>
    protected override IEnumerable<IRecordDataSet> DataSets => _dataSets;
}

/// <summary>
/// One row per KPI snapshot, with the KPIs of one group.
/// </summary>
public abstract class ProfessionalServicesKpiSnapshotDataSet : IndexedReportDataSet<ProfessionalServicesKpiSnapshot, KpiSnapshotIndex>, IProfessionalServicesAnalyticsReportDataSet
{
    private protected ProfessionalServicesKpiSnapshotDataSet(
        DataSetDescriptor descriptor,
        ISession session,
        IAuthorizationService authorizationService,
        IStringLocalizer stringLocalizer,
        IReadOnlyList<(string Name, LocalizedString Label)> kpis,
        Permission permission)
        : base(descriptor, session, authorizationService, ProfessionalServicesAnalyticsConstants.CollectionName, permission, ProfessionalServicesAnalyticsPermissions.ViewSiteWideProfessionalServicesTrends)
    {
        var S = stringLocalizer;
        var snapshot = S["Snapshot"].Value;
        var values = S["KPIs"].Value;

        AddField("SnapshotId", S["Snapshot ID"], DataFieldType.Text, row => row.ItemId, snapshot).Identifier();
        AddField(nameof(ProfessionalServicesKpiSnapshot.Date), S["Day"], DataFieldType.Date, row => row.Date.ToDateTime(TimeOnly.MinValue), snapshot);
        AddField(nameof(ProfessionalServicesKpiSnapshot.PeriodStart), S["Period first day"], DataFieldType.Date, row => row.PeriodStart.ToDateTime(TimeOnly.MinValue), snapshot);

        foreach (var (name, label) in kpis)
        {
            AddField(name, label, DataFieldType.Decimal, row => row.Values.GetValueOrDefault(name), values);
        }

        CompleteDescription();
    }

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, System.Linq.Expressions.Expression<Func<KpiSnapshotIndex, string>>> KeyColumns =>
        new Dictionary<string, System.Linq.Expressions.Expression<Func<KpiSnapshotIndex, string>>>(StringComparer.Ordinal)
        {
            ["SnapshotId"] = index => index.ItemId,
        };
}

/// <summary>
/// The service and delivery KPIs of each snapshot, read only with <see cref="ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesAnalytics"/>
/// and <see cref="ProfessionalServicesAnalyticsPermissions.ViewSiteWideProfessionalServicesTrends"/>.
/// </summary>
public sealed class ProfessionalServicesKpiSnapshotsDataSet : ProfessionalServicesKpiSnapshotDataSet
{
    /// <summary>The name of the data set.</summary>
    public const string DataSetName = "KpiSnapshots";

    /// <summary>
    /// Initializes a new instance of the <see cref="ProfessionalServicesKpiSnapshotsDataSet"/> class.
    /// </summary>
    public ProfessionalServicesKpiSnapshotsDataSet(ISession session, IAuthorizationService authorizationService, IStringLocalizer<ProfessionalServicesKpiSnapshotsDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["Professional services KPI snapshots"], stringLocalizer["One row per day: the service and delivery KPIs of the month to date up to that day, for the whole site."]),
            session,
            authorizationService,
            stringLocalizer,
            [
                (ProfessionalServicesKpiNames.UtilizationPercent, stringLocalizer["Utilization %"]),
                (ProfessionalServicesKpiNames.SlaAttainmentPercent, stringLocalizer["Service level attainment %"]),
                (ProfessionalServicesKpiNames.FirstResponseMedianMinutes, stringLocalizer["Median first response (minutes)"]),
                (ProfessionalServicesKpiNames.ResolutionMedianMinutes, stringLocalizer["Median resolution (minutes)"]),
                (ProfessionalServicesKpiNames.FirstContactResolutionPercent, stringLocalizer["First contact resolution %"]),
                (ProfessionalServicesKpiNames.CsatAverage, stringLocalizer["Average CSAT"]),
                (ProfessionalServicesKpiNames.ReopenPercent, stringLocalizer["Reopen rate %"]),
                (ProfessionalServicesKpiNames.OpenTickets, stringLocalizer["Open tickets"]),
                (ProfessionalServicesKpiNames.TimeApprovalCompliancePercent, stringLocalizer["Time approval compliance %"]),
                (ProfessionalServicesKpiNames.ChangeSuccessPercent, stringLocalizer["Change success rate %"]),
            ],
            ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesAnalytics)
    {
    }
}

/// <summary>
/// The financial KPIs of each snapshot, read only with <see cref="ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesFinancials"/> and
/// <see cref="ProfessionalServicesAnalyticsPermissions.ViewSiteWideProfessionalServicesTrends"/>.
/// </summary>
public sealed class ProfessionalServicesFinancialKpiSnapshotsDataSet : ProfessionalServicesKpiSnapshotDataSet
{
    /// <summary>The name of the data set.</summary>
    public const string DataSetName = "FinancialKpiSnapshots";

    /// <summary>
    /// Initializes a new instance of the <see cref="ProfessionalServicesFinancialKpiSnapshotsDataSet"/> class.
    /// </summary>
    public ProfessionalServicesFinancialKpiSnapshotsDataSet(ISession session, IAuthorizationService authorizationService, IStringLocalizer<ProfessionalServicesFinancialKpiSnapshotsDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["Professional services financial KPI snapshots"], stringLocalizer["One row per day: the financial KPIs of the month to date up to that day, for the whole site."]),
            session,
            authorizationService,
            stringLocalizer,
            [
                (ProfessionalServicesKpiNames.RealizationPercent, stringLocalizer["Realization %"]),
                (ProfessionalServicesKpiNames.Mrr, stringLocalizer["MRR"]),
                (ProfessionalServicesKpiNames.Arr, stringLocalizer["ARR"]),
                (ProfessionalServicesKpiNames.ChurnPercent, stringLocalizer["Churn %"]),
                (ProfessionalServicesKpiNames.UnbilledWip, stringLocalizer["Unbilled work"]),
                (ProfessionalServicesKpiNames.Receivables, stringLocalizer["Receivables"]),
                (ProfessionalServicesKpiNames.Dso, stringLocalizer["DSO (days)"]),
            ],
            ProfessionalServicesAnalyticsPermissions.ViewProfessionalServicesFinancials)
    {
    }
}
