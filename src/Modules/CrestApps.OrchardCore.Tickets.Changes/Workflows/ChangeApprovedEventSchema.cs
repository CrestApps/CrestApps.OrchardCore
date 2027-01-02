namespace CrestApps.OrchardCore.Tickets.Changes.Workflows;

internal sealed class ChangeApprovedEventSchema : ChangeEventSchema
{
    public override string Name => TicketsCmdbConstants.Events.ChangeApproved;

    protected override string DisplayText => "Change Approved";

    protected override string Description => "Starts when every stage of a change's CAB approved it. " + Input;
}
