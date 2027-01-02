using CrestApps.OrchardCore.Reports.DataSources;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Reports;

/// <summary>
/// The Time Approval data source, for reports and data pipelines: the approval of each person's periods (compliance:
/// submitted on time or late, approved, posted) and the time entries with where each is in that approval.
/// </summary>
public sealed class TimeApprovalReportDataSource : RecordDataSource, IDataSource
{
    private readonly ITimeApprovalReportDataSet[] _dataSets;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeApprovalReportDataSource"/> class.
    /// </summary>
    /// <param name="dataSets">The data sets.</param>
    public TimeApprovalReportDataSource(IEnumerable<ITimeApprovalReportDataSet> dataSets)
    {
        _dataSets = dataSets.ToArray();
    }

    /// <summary>
    /// Gets the name of the data source.
    /// </summary>
    public static string Name => "TimeApproval";

    /// <summary>
    /// Gets the name people see.
    /// </summary>
    public static LocalizationSource DisplayName { get; } = LocalizationSource.Create<TimeApprovalReportDataSource>("Time approval");

    /// <summary>
    /// Gets what the data source holds.
    /// </summary>
    public static LocalizationSource Description { get; } = LocalizationSource.Create<TimeApprovalReportDataSource>("The approval of each person's periods of time, and the time entries with where each is in that approval.");

    /// <inheritdoc/>
    protected override IEnumerable<IRecordDataSet> DataSets => _dataSets;
}
