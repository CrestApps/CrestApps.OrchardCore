namespace CrestApps.OrchardCore.TimeTracker.Approvals.Workflows;

internal sealed class TimeEntryPostedEventSchema : TimeApprovalEventSchemaBase
{
    public override string Name => nameof(TimeEntryPostedEvent);

    protected override string DisplayText => "Time Entry Posted";

    protected override string Description => "Starts for each entry of an approved period when it is posted. Input: ApprovalId, EntryId, UserId, StageId, WorkRoleId, ChargedTo, BilledMinutes and BillableItemId.";
}
