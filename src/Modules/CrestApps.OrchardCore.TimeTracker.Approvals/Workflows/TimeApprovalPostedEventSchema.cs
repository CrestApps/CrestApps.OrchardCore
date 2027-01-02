namespace CrestApps.OrchardCore.TimeTracker.Approvals.Workflows;

internal sealed class TimeApprovalPostedEventSchema : TimeApprovalEventSchemaBase
{
    public override string Name => nameof(TimeApprovalPostedEvent);

    protected override string DisplayText => "Time Approval Posted";

    protected override string Description => "Starts when an approved period's billable time is posted. Input as Time Approval Changed.";
}
