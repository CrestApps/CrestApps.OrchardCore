namespace CrestApps.OrchardCore.Projects.Workflows;

internal sealed class ChangeOrderChangedEventSchema : ProjectsEventSchema
{
    public override string Name => nameof(ChangeOrderChangedEvent);

    protected override string DisplayText => "Change Order Changed";

    protected override string Description => "Starts when a change order is added, changed, moves on its life cycle or is removed. Input: ProjectId, ChangeOrderId, Number, Title, Status and Change (Created, Updated or Deleted).";
}
