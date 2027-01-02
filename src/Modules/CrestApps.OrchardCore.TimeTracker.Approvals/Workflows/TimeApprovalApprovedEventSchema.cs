namespace CrestApps.OrchardCore.TimeTracker.Approvals.Workflows;

internal sealed class TimeApprovalApprovedEventSchema : TimeApprovalEventSchemaBase
{
    public override string Name => nameof(TimeApprovalApprovedEvent);

    protected override string DisplayText => "Time Approval Approved";

    protected override string Description => "Starts when a person's period of time is approved. Input as Time Approval Changed.";
}
