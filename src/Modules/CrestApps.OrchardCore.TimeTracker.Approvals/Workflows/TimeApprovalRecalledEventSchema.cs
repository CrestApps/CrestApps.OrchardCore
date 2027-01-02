namespace CrestApps.OrchardCore.TimeTracker.Approvals.Workflows;

internal sealed class TimeApprovalRecalledEventSchema : TimeApprovalEventSchemaBase
{
    public override string Name => nameof(TimeApprovalRecalledEvent);

    protected override string DisplayText => "Time Approval Recalled";

    protected override string Description => "Starts when a submitted or approved period of time is recalled. Input as Time Approval Changed.";
}
