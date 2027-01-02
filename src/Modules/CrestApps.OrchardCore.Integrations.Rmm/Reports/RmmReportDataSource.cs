using CrestApps.OrchardCore.Reports.DataSources;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Integrations.Rmm.Reports;

/// <summary>
/// The RMM data source, for reports and data pipelines: the alerts the tools raised (and the tickets they opened), and
/// the devices synced. It needs <see cref="RmmPermissions.ManageIntegrations"/>.
/// </summary>
public sealed class RmmReportDataSource : RecordDataSource, IDataSource
{
    private readonly IRmmReportDataSet[] _dataSets;

    /// <summary>
    /// Initializes a new instance of the <see cref="RmmReportDataSource"/> class.
    /// </summary>
    /// <param name="dataSets">The data sets.</param>
    public RmmReportDataSource(IEnumerable<IRmmReportDataSet> dataSets)
    {
        _dataSets = dataSets.ToArray();
    }

    /// <summary>Gets the name of the data source.</summary>
    public static string Name => "Rmm";

    /// <summary>Gets the name people see.</summary>
    public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<RmmReportDataSource>("RMM");

    /// <summary>Gets what the data source holds.</summary>
    public static LocalizationSource Description { get; } = LocalizationSource.Create<RmmReportDataSource>("The alerts RMM tools raised with the tickets they opened, and the devices synced from them, by account.");

    /// <inheritdoc/>
    protected override IEnumerable<IRecordDataSet> DataSets => _dataSets;
}
