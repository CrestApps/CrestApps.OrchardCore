using CrestApps.OrchardCore.Reports.DataSources;
using OrchardCore.ContentManagement;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tickets.Changes.Reports;

/// <summary>
/// The Changes data source, for reports and data pipelines: the changes, their type, risk, state, window and approval.
/// A person reads the changes of the desks whose every ticket they may view.
/// </summary>
public sealed class ChangesReportDataSource : RecordDataSource, IDataSource
{
    private readonly IChangesReportDataSet[] _dataSets;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChangesReportDataSource"/> class.
    /// </summary>
    /// <param name="dataSets">The data sets.</param>
    public ChangesReportDataSource(IEnumerable<IChangesReportDataSet> dataSets)
    {
        _dataSets = dataSets.ToArray();
    }

    /// <summary>
    /// Gets the name of the data source.
    /// </summary>
    public static string Name => "Changes";

    /// <summary>
    /// Gets the name people see.
    /// </summary>
    public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<ChangesReportDataSource>("Changes");

    /// <summary>
    /// Gets what the data source holds.
    /// </summary>
    public static LocalizationSource Description { get; } = LocalizationSource.Create<ChangesReportDataSource>("The changes: their type, risk, state, planned and actual windows and approval, for change success, emergency ratio and CAB reports.");

    /// <inheritdoc/>
    protected override IEnumerable<IRecordDataSet> DataSets => _dataSets;
}
