namespace CrestApps.OrchardCore.TimeTracker.Approvals.Workflows;

internal sealed class TimeApprovalChangedEventSchema : TimeApprovalEventSchemaBase
{
    public override string Name => nameof(TimeApprovalChangedEvent);

    protected override string DisplayText => "Time Approval Changed";

    protected override string Description => "Starts on every change of a time approval. Input: ApprovalId, UserId, UserName, StaffMemberId, PeriodStart, PeriodEnd, Status, TotalMinutes, BillableMinutes, Action (Submitted, Recalled, Approved, Rejected, Posted or Reversed) and Actor.";
}
