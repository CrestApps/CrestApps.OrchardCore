namespace CrestApps.OrchardCore.TimeTracker.Approvals.Workflows;

internal sealed class TimeApprovalRejectedEventSchema : TimeApprovalEventSchemaBase
{
    public override string Name => nameof(TimeApprovalRejectedEvent);

    protected override string DisplayText => "Time Approval Rejected";

    protected override string Description => "Starts when a person's period of time is sent back. Input as Time Approval Changed.";
}
