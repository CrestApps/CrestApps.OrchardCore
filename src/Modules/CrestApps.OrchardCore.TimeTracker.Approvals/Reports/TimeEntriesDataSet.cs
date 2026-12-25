using System.Linq.Expressions;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.TimeTracker.Core.Indexes;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using YesSql;
using YesSql.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Reports;

/// <summary>
/// One row per closed time entry: whose, which stage, when, how many minutes, the record it is charged to, the work
/// role, and where it is in the approval of its period. It holds no money. The reader sees the entries of the people
/// their time approval scope allows: their own, the people they manage, or everyone's with View time entries.
/// </summary>
public sealed class TimeEntriesDataSet : IndexedReportDataSet<TimeEntry, TimeEntryIndex>, ITimeApprovalReportDataSet
{
    /// <summary>
    /// The name of the data set.
    /// </summary>
    public const string DataSetName = "TimeEntries";

    /// <summary>
    /// The field of the entry's id.
    /// </summary>
    public const string EntryIdField = "EntryId";

    /// <summary>
    /// The field of the entry's start.
    /// </summary>
    public const string StartField = "StartUtc";

    private readonly ITimeApprovalAccessService _access;
    private readonly IStaffMemberManager _staff;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeEntriesDataSet"/> class.
    /// </summary>
    public TimeEntriesDataSet(
        ISession session,
        IAuthorizationService authorizationService,
        ITimeApprovalAccessService access,
        IStaffMemberManager staff,
        IStringLocalizer<TimeEntriesDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(
                DataSetName,
                stringLocalizer["Time entries"],
                stringLocalizer["One row per closed time entry: the person, stage, start and end, minutes, the record it is charged to, the work role, and where it is in the approval of its period. It holds no money."]),
            session,
            authorizationService,
            TimeTrackerConstants.CollectionName,
            TimeTrackerPermissions.TrackOwnTime)
    {
        _access = access;
        _staff = staff;

        var S = stringLocalizer;
        var entry = S["Time entry"].Value;

        AddField(EntryIdField, S["Time entry ID"], DataFieldType.Text, row => row.ItemId, entry).Identifier();
        AddField(nameof(TimeEntry.UserId), S["User ID"], DataFieldType.Text, row => row.UserId, entry).Identifier();
        AddField(nameof(TimeEntry.UserName), S["Person"], DataFieldType.Text, row => row.UserName, entry);
        AddField(nameof(TimeEntry.StageId), S["Stage ID"], DataFieldType.Text, row => row.StageId, entry).Identifier();
        AddField(StartField, S["Start"], DataFieldType.DateTime, row => row.StartUtc, entry);
        AddField(nameof(TimeEntry.EndUtc), S["End"], DataFieldType.DateTime, row => row.EndUtc, entry);
        AddField("Minutes", S["Minutes"], DataFieldType.Integer, row => (long)Math.Round((row.EndUtc.GetValueOrDefault(row.StartUtc) - row.StartUtc).TotalMinutes), entry);
        AddField("ChargedToKind", S["Charged to kind"], DataFieldType.Text, row => row.ChargedTo.IsEmpty ? null : row.ChargedTo.Kind, entry).Description = S["The kind of record the time counts against, such as Agreement; empty when it counts against nothing."].Value;
        AddField("ChargedToId", S["Charged to ID"], DataFieldType.Text, row => row.ChargedTo.IsEmpty ? null : row.ChargedTo.Id, entry).Identifier();
        AddField(nameof(TimeEntry.Source), S["Source"], DataFieldType.Text, row => row.Source, entry);
        AddField(nameof(TimeEntry.SourceRef), S["Source reference"], DataFieldType.Text, row => row.SourceRef, entry).Description = S["What in the source the time is for, such as a ticket or a project task."].Value;
        AddField(nameof(TimeEntry.WorkRoleId), S["Work role ID"], DataFieldType.Text, row => row.WorkRoleId, entry).Identifier();
        AddField(nameof(TimeEntry.ApprovalState), S["Approval state"], DataFieldType.Text, row => row.ApprovalState.ToString(), entry).Description = S["Open, Submitted, Approved or Posted."].Value;
        AddField(nameof(TimeEntry.ApprovalId), S["Time approval ID"], DataFieldType.Text, row => row.ApprovalId, entry)
            .Identifier(new DataFieldReference(TimeApprovalReportDataSource.Name, TimeApprovalComplianceDataSet.DataSetName, TimeApprovalComplianceDataSet.ApprovalIdField));
        AddField("BillableItemId", S["Billable item ID"], DataFieldType.Text, row => row.PostedBillableItemId, entry).Identifier();
        AddField(nameof(TimeEntry.BilledInvoiceId), S["Invoice ID"], DataFieldType.Text, row => row.BilledInvoiceId, entry).Identifier();

        CompleteDescription();
    }

    /// <inheritdoc/>
    protected override (string Field, Expression<Func<TimeEntryIndex, DateTime>> Column)? DateColumn
        => (StartField, index => index.StartUtc);

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, Expression<Func<TimeEntryIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<TimeEntryIndex, string>>>(StringComparer.Ordinal)
        {
            [EntryIdField] = index => index.ItemId,
            [nameof(TimeEntry.UserId)] = index => index.UserId,
            [nameof(TimeEntry.StageId)] = index => index.StageId,
            [nameof(TimeEntry.WorkRoleId)] = index => index.WorkRoleId,
        };

    // Minutes are computed from two columns, so nothing is summed in the database.
    /// <inheritdoc/>
    protected override bool CanAggregate => false;

    /// <inheritdoc/>
    protected override void DescribeColumns(ReportIndexConditions<TimeEntryIndex> columns)
    {
        columns.Text(nameof(TimeEntry.ApprovalState), nameof(TimeEntryIndex.ApprovalState));
        columns.Text(nameof(TimeEntry.Source), nameof(TimeEntryIndex.Source));
    }

    /// <inheritdoc/>
    protected override async Task<Func<IQueryIndex<TimeEntryIndex>, IQueryIndex<TimeEntryIndex>>> RestrictAsync(DataSourceContext context, CancellationToken cancellationToken)
    {
        if (await _access.GetScopeAsync(context?.User, cancellationToken) is not { } scope)
        {
            return null;
        }

        if (scope.All)
        {
            return rows => rows.Where(index => !index.IsOpen);
        }

        // The entries keep the person's user, so the people a manager manages are found by their users.
        var users = new HashSet<string>(scope.UserIds ?? [], StringComparer.Ordinal);

        foreach (var staffMemberId in scope.StaffMemberIds ?? [])
        {
            if (await _staff.FindByIdAsync(staffMemberId, cancellationToken) is { UserId: { Length: > 0 } userId })
            {
                users.Add(userId);
            }
        }

        if (users.Count == 0)
        {
            return null;
        }

        var ids = users.ToArray();

        return rows => rows.Where(index => !index.IsOpen && index.UserId.IsIn(ids));
    }
}
