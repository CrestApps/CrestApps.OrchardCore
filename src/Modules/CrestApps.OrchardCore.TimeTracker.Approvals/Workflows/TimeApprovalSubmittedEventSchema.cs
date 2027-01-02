namespace CrestApps.OrchardCore.TimeTracker.Approvals.Workflows;

internal sealed class TimeApprovalSubmittedEventSchema : TimeApprovalEventSchemaBase
{
    public override string Name => nameof(TimeApprovalSubmittedEvent);

    protected override string DisplayText => "Time Approval Submitted";

    protected override string Description => "Starts when a person's period of time is submitted for approval. Input as Time Approval Changed.";
}
