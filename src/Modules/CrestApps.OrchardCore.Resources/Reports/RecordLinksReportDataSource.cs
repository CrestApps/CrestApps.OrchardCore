using CrestApps.OrchardCore.Reports.DataSources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Resources.Reports;

/// <summary>
/// The Record links data source: which records of any modules are linked, and how, for reports and data pipelines.
/// </summary>
public sealed class RecordLinksReportDataSource : RecordDataSource, IDataSource
{
    private readonly IRecordLinksReportDataSet[] _dataSets;

    /// <summary>
    /// Initializes a new instance of the <see cref="RecordLinksReportDataSource"/> class.
    /// </summary>
    /// <param name="dataSets">The data sets.</param>
    public RecordLinksReportDataSource(IEnumerable<IRecordLinksReportDataSet> dataSets)
    {
        _dataSets = dataSets.ToArray();
    }

    /// <summary>
    /// Gets the data source's technical name.
    /// </summary>
    public static string Name => "RecordLinks";

    /// <summary>
    /// Gets the data source's name.
    /// </summary>
    public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<RecordLinksReportDataSource>("Record links");

    /// <summary>
    /// Gets the data source's description.
    /// </summary>
    public static LocalizationSource Description { get; } = LocalizationSource.Create<RecordLinksReportDataSource>("The links between records of any modules: which two records, how they relate and when the link was made.");

    /// <inheritdoc />
    protected override IEnumerable<IRecordDataSet> DataSets => _dataSets;
}
