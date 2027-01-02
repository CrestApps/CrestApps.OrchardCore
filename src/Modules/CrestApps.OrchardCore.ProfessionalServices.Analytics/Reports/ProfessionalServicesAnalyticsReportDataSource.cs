using CrestApps.OrchardCore.Reports.DataSources;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using OrchardCore.Security.Permissions;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Reports;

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
