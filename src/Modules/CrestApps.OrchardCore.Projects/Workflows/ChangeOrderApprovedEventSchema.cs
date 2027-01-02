namespace CrestApps.OrchardCore.Projects.Workflows;

internal sealed class ChangeOrderApprovedEventSchema : ProjectsEventSchema
{
    public override string Name => nameof(ChangeOrderApprovedEvent);

    protected override string DisplayText => "Change Order Approved";

    protected override string Description => "Starts when a change order is approved and added to its project's budget. Input: ProjectId, ChangeOrderId, Number, Title and DecidedBy.";
}
