using CrestApps.OrchardCore.Reports.DataSources;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Rates.Reports;

/// <summary>
/// The Rates data source, for reports and data pipelines: the rate card register and the work roles. It holds bill rates
/// only: the cost of people's hours is never in it, so it needs <see cref="RatesPermissions.ViewBillRates"/> and nothing
/// more.
/// </summary>
public sealed class RatesReportDataSource : RecordDataSource, IDataSource
{
    private readonly IRatesReportDataSet[] _dataSets;

    /// <summary>
    /// Initializes a new instance of the <see cref="RatesReportDataSource"/> class.
    /// </summary>
    /// <param name="dataSets">The data sets.</param>
    public RatesReportDataSource(IEnumerable<IRatesReportDataSet> dataSets)
    {
        _dataSets = dataSets.ToArray();
    }

    /// <summary>
    /// Gets the name of the data source.
    /// </summary>
    public static string Name => "Rates";

    /// <summary>
    /// Gets the name people see.
    /// </summary>
    public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<RatesReportDataSource>("Rates");

    /// <summary>
    /// Gets what the data source holds.
    /// </summary>
    public static LocalizationSource Description { get; } = LocalizationSource.Create<RatesReportDataSource>("The rate cards with their bill rates by work role and stage, and the work roles. It holds no cost of anyone's hour.");

    /// <inheritdoc/>
    protected override IEnumerable<IRecordDataSet> DataSets => _dataSets;
}
