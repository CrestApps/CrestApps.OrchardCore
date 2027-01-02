namespace CrestApps.OrchardCore.Tickets.Changes.Workflows;

internal sealed class ChangeBackedOutEventSchema : ChangeEventSchema
{
    public override string Name => TicketsCmdbConstants.Events.ChangeBackedOut;

    protected override string DisplayText => "Change Backed Out";

    protected override string Description => "Starts when a change failed and was backed out. " + Input;
}
