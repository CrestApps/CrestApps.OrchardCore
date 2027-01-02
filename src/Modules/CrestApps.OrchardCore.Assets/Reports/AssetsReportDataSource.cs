using CrestApps.OrchardCore.Reports.DataSources;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Assets.Reports;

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
