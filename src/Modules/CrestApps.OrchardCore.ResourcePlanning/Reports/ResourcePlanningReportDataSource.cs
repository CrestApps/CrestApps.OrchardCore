using CrestApps.OrchardCore.ResourcePlanning.Services;
using CrestApps.OrchardCore.Reports.DataSources;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.ResourcePlanning.Reports;

/// <summary>
/// The Resource Planning data source, for reports and data pipelines (plan M12 L): the allocations, and each person's
/// capacity, demand and utilization by day. Every data set reads only the people the reader may see
/// (<see cref="IResourcePlanningAccessService"/>).
/// </summary>
public sealed class ResourcePlanningReportDataSource : RecordDataSource, IDataSource
{
    private readonly IResourcePlanningReportDataSet[] _dataSets;

    /// <summary>
    /// Initializes a new instance of the <see cref="ResourcePlanningReportDataSource"/> class.
    /// </summary>
    /// <param name="dataSets">The data sets.</param>
    public ResourcePlanningReportDataSource(IEnumerable<IResourcePlanningReportDataSet> dataSets)
    {
        _dataSets = dataSets.ToArray();
    }

    /// <summary>
    /// Gets the name of the data source.
    /// </summary>
    public static string Name => "ResourcePlanning";

    /// <summary>
    /// Gets the name people see.
    /// </summary>
    public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<ResourcePlanningReportDataSource>("Resource planning");

    /// <summary>
    /// Gets what the data source holds.
    /// </summary>
    public static LocalizationSource Description { get; } = LocalizationSource.Create<ResourcePlanningReportDataSource>("The hours booked of the people the reader may see, and each person's capacity, demand and utilization by day.");

    /// <inheritdoc/>
    protected override IEnumerable<IRecordDataSet> DataSets => _dataSets;
}
