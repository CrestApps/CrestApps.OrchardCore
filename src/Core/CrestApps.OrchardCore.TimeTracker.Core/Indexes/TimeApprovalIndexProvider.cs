using CrestApps.OrchardCore.TimeTracker.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.TimeTracker.Core.Indexes;

/// <summary>
/// Maps time approvals to their index.
/// </summary>
public sealed class TimeApprovalIndexProvider : IndexProvider<TimeApproval>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TimeApprovalIndexProvider"/> class.
    /// </summary>
    public TimeApprovalIndexProvider()
    {
        CollectionName = TimeTrackerConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<TimeApproval> context)
        => context.For<TimeApprovalIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(approval => new TimeApprovalIndex
            {
                ItemId = approval.ItemId,
                UserId = approval.UserId,
                UserName = approval.UserName?.Length > TimeApprovalIndexSchema.NameLength ? approval.UserName[..TimeApprovalIndexSchema.NameLength] : approval.UserName,
                StaffMemberId = approval.StaffMemberId,
                PeriodStart = approval.PeriodStart.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
                PeriodEnd = approval.PeriodEnd.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
                PeriodStartUtc = approval.PeriodStartUtc,
                PeriodEndUtc = approval.PeriodEndUtc,
                Status = approval.Status.ToString(),
                IsLocked = approval.IsLocked,
                ApprovalRequestId = approval.ApprovalRequestId,
                SubmittedUtc = approval.SubmittedUtc,
            });
}
