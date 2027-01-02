namespace CrestApps.OrchardCore.Tickets.Changes.Workflows;

internal sealed class ChangeStateChangedEventSchema : ChangeEventSchema
{
    public override string Name => TicketsCmdbConstants.Events.ChangeStateChanged;

    protected override string DisplayText => "Change State Changed";

    protected override string Description => "Starts whenever a change moves to another state. " + Input;
}
