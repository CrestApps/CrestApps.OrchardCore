namespace CrestApps.OrchardCore.Tickets.Changes.Workflows;

internal sealed class ChangeImplementedEventSchema : ChangeEventSchema
{
    public override string Name => TicketsCmdbConstants.Events.ChangeImplemented;

    protected override string DisplayText => "Change Implemented";

    protected override string Description => "Starts when a change is implemented. " + Input;
}
