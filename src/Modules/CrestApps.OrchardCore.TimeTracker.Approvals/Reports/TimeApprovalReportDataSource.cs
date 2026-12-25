using System.Linq.Expressions;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using CrestApps.OrchardCore.TimeTracker.Approvals.Services;
using CrestApps.OrchardCore.TimeTracker.Core.Indexes;
using CrestApps.OrchardCore.TimeTracker.Core.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using OrchardCore.Localization;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Reports;

/// <summary>
/// A data set of the Time Approval data source.
/// </summary>
public interface ITimeApprovalReportDataSet : IRecordDataSet
{
}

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

/// <summary>
/// One row per time approval: whose period, its status, when it was submitted and decided, when it was due (the day
/// after its last day), whether it was submitted late (after that day), and its hours. The reader sees the approvals their scope allows.
/// </summary>
public sealed class TimeApprovalComplianceDataSet : IndexedReportDataSet<TimeApproval, TimeApprovalIndex>, ITimeApprovalReportDataSet
{
    /// <summary>
    /// The name of the data set.
    /// </summary>
    public const string DataSetName = "TimeApprovalCompliance";

    /// <summary>
    /// The field of the approval's id.
    /// </summary>
    public const string ApprovalIdField = "ApprovalId";

    /// <summary>
    /// The field of the day the period's time is due.
    /// </summary>
    public const string DueDateField = "DueDate";

    /// <summary>
    /// The field of whether the period's time was first submitted after its due day.
    /// </summary>
    public const string SubmittedLateField = "SubmittedLate";

    private readonly ITimeApprovalAccessService _access;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeApprovalComplianceDataSet"/> class.
    /// </summary>
    public TimeApprovalComplianceDataSet(
        ISession session,
        IAuthorizationService authorizationService,
        ITimeApprovalAccessService access,
        IStringLocalizer<TimeApprovalComplianceDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(
                DataSetName,
                stringLocalizer["Time approval compliance"],
                stringLocalizer["One row per person and period: the approval's status, when it was due, submitted and decided, whether it was submitted after its due day, and its hours."]),
            session,
            authorizationService,
            TimeTrackerConstants.CollectionName,
            TimeTrackerPermissions.TrackOwnTime)
    {
        _access = access;

        var S = stringLocalizer;
        var approval = S["Time approval"].Value;

        AddField(ApprovalIdField, S["Time approval ID"], DataFieldType.Text, row => row.ItemId, approval).Identifier();
        AddField(nameof(TimeApproval.UserId), S["User ID"], DataFieldType.Text, row => row.UserId, approval);
        AddField(nameof(TimeApproval.UserName), S["Person"], DataFieldType.Text, row => row.UserName, approval);
        AddField(nameof(TimeApproval.StaffMemberId), S["Staff member ID"], DataFieldType.Text, row => row.StaffMemberId, approval);
        AddField(nameof(TimeApproval.PeriodStart), S["First day"], DataFieldType.Date, row => row.PeriodStart.ToDateTime(TimeOnly.MinValue), approval);
        AddField(nameof(TimeApproval.PeriodEnd), S["Last day"], DataFieldType.Date, row => row.PeriodEnd.ToDateTime(TimeOnly.MinValue), approval);
        AddField(nameof(TimeApproval.Status), S["Status"], DataFieldType.Text, row => row.Status.ToString(), approval);
        AddField(DueDateField, S["Due"], DataFieldType.Date, row => TimeApprovalDays.DueDate(row.PeriodEnd).ToDateTime(TimeOnly.MinValue), approval).Description = S["The day the period's time is due: the day after its last day."].Value;
        AddField(nameof(TimeApproval.SubmittedUtc), S["Submitted"], DataFieldType.DateTime, row => row.SubmittedUtc, approval);
        AddField(nameof(TimeApproval.DecidedUtc), S["Decided"], DataFieldType.DateTime, row => row.DecidedUtc, approval);
        AddField(SubmittedLateField, S["Submitted late"], DataFieldType.Boolean, row => TimeApprovalDays.IsSubmittedLate(row.SubmittedUtc, row.PeriodEnd, row.TimeZoneId), approval).Description = S["Whether it was first submitted after its due day, the day after the period's last day."].Value;
        AddField(nameof(TimeApproval.ApprovedThrough), S["Approved through"], DataFieldType.Text, row => row.ApprovedThrough, approval);
        AddField("Hours", S["Hours"], DataFieldType.Decimal, row => Math.Round(row.TotalMinutes / 60m, 2), approval);
        AddField("BillableHours", S["Billable hours"], DataFieldType.Decimal, row => Math.Round(row.BillableMinutes / 60m, 2), approval);

        CompleteDescription();
    }

    /// <inheritdoc/>
    protected override (string Field, Expression<Func<TimeApprovalIndex, DateTime>> Column)? DateColumn
        => (nameof(TimeApproval.PeriodStart), index => index.PeriodStart);

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, Expression<Func<TimeApprovalIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<TimeApprovalIndex, string>>>(StringComparer.Ordinal)
        {
            [ApprovalIdField] = index => index.ItemId,
            [nameof(TimeApproval.UserId)] = index => index.UserId,
        };

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, string> GetAggregateColumns()
        => new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [nameof(TimeApproval.UserId)] = nameof(TimeApprovalIndex.UserId),
            [nameof(TimeApproval.StaffMemberId)] = nameof(TimeApprovalIndex.StaffMemberId),
            [nameof(TimeApproval.Status)] = nameof(TimeApprovalIndex.Status),
        };

    /// <inheritdoc/>
    protected override void DescribeColumns(ReportIndexConditions<TimeApprovalIndex> columns)
    {
        columns.Text(nameof(TimeApproval.Status), nameof(TimeApprovalIndex.Status));
    }

    /// <inheritdoc/>
    protected override async Task<Func<IQueryIndex<TimeApprovalIndex>, IQueryIndex<TimeApprovalIndex>>> RestrictAsync(DataSourceContext context, CancellationToken cancellationToken)
    {
        if (await _access.GetScopeAsync(context?.User, cancellationToken) is not { } scope
            || (!scope.All && scope.UserIds.Count == 0 && scope.StaffMemberIds.Count == 0))
        {
            return null;
        }

        return rows => TimeApprovalScopeFilter.Apply(rows, scope);
    }
}
